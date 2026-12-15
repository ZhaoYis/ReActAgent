using ReActAgent.Abstractions.Models;
using ReActAgent.Cli;
using ReActAgent.Core.Observability;

namespace ReActAgent.Tests.Cli;

/// <summary>
/// 验证控制台轨迹渲染器的状态管理。
/// </summary>
/// <remarks>
/// 渲染器在宿主进程内是单例并被多次任务复用：上一次任务若以异常结束，
/// 它的流式内容会残留并影响下一次任务的判定，因此必须支持显式重置。
/// </remarks>
public sealed class ConsoleRendererTests
{
    [Fact]
    public void OnContentDelta_记录增量_缓冲区保留已输出内容()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnContentDelta("你好");

        renderer.HasStreamedContent.Should().BeTrue();
        renderer.StreamedContent.Should().Be("你好");
    }

    [Fact]
    public void Reset_清空流式内容与标记_状态回到初始态()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));
        renderer.OnContentDelta("上一次任务的内容");

        renderer.Reset();

        renderer.HasStreamedContent.Should().BeFalse();
        renderer.StreamedContent.Should().BeEmpty();
    }

    [Fact]
    public void Reset_多次调用_不抛异常且状态保持为空()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));
        renderer.OnContentDelta("内容");

        renderer.Reset();
        renderer.Reset();

        renderer.HasStreamedContent.Should().BeFalse();
        renderer.StreamedContent.Should().BeEmpty();
    }

    [Fact]
    public void OnContentDelta_内容为空_不改变状态()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnContentDelta(string.Empty);

        renderer.HasStreamedContent.Should().BeFalse();
        renderer.StreamedContent.Should().BeEmpty();
    }

    [Fact]
    public void OnStep_推理阶段_输出思考与耗时()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.Reasoning,
            Thought = "先查天气",
            Duration = TimeSpan.FromMilliseconds(120),
            TimeToFirstToken = TimeSpan.FromMilliseconds(30),
        });

        var line = renderer.Lines.Should().ContainSingle(l => l.Contains("思考")).Subject;
        line.Should().Contain("先查天气");
        line.Should().Contain("耗时 120ms");
        line.Should().Contain("首字 30ms");
    }

    [Fact]
    public void OnStep_观测失败_输出错误身份()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.Observation,
            ToolName = "read_file",
            Observation = "文件不存在",
            IsError = true,
            ErrorName = "tool_not_found",
            Duration = TimeSpan.FromMilliseconds(5),
        });

        var line = renderer.Lines.Should().ContainSingle(l => l.Contains("错误")).Subject;
        line.Should().Contain("tool_not_found");
        line.Should().Contain("耗时 5ms");
    }

    [Fact]
    public void OnStep_迭代变化_输出轮次分隔行()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnStep(new AgentStep { Iteration = 0, Phase = AgentStepPhase.Reasoning, Thought = "一" });
        renderer.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.Reasoning, Thought = "二" });

        renderer.Lines.Should().ContainSingle(l => l.Contains("第 1 轮"));
        renderer.Lines.Should().ContainSingle(l => l.Contains("第 2 轮"));
    }

    [Fact]
    public void OnStep_最终答案_输出用量汇总与终止原因()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.FinalAnswer,
            FinalAnswer = "答案",
            Usage = new TokenUsage { PromptTokens = 10, CompletionTokens = 5, TotalTokens = 15 },
            TerminationReason = "final_answer",
        });

        var summary = renderer.Lines.Should().Contain(l => l.Contains("汇总")).Subject;
        summary.Should().Contain("token 15");
        summary.Should().Contain("终止原因 final_answer");
    }

    [Fact]
    public void OnStep_子代理的步骤_带来源前缀()
    {
        // 主代理与子代理共用同一个渲染器：没有前缀就无法分辨哪一行是谁产生的。
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.Action,
            ToolName = "web_search",
            ArgumentsJson = "{}",
            AgentName = "researcher",
        });

        renderer.Lines.Should().ContainSingle(l => l.Contains("[researcher]") && l.Contains("行动"));
    }

    [Fact]
    public void OnStep_主代理的步骤_不带来源前缀()
    {
        // 主代理默认不命名：既有控制台输出的形态因此完全不变。
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnStep(new AgentStep { Iteration = 0, Phase = AgentStepPhase.Action, ToolName = "read_file" });

        renderer.Lines.Should().ContainSingle(l => l.Contains("行动"));
        renderer.Lines.Should().NotContain(l => l.Contains("["));
    }

    [Fact]
    public void OnStep_两个代理的轮次_各自计数()
    {
        // 主代理的第 1 轮与子代理的第 1 轮是两件事，不能合并。
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnStep(new AgentStep { Iteration = 0, Phase = AgentStepPhase.Reasoning, Thought = "主" });
        renderer.OnStep(new AgentStep { Iteration = 0, Phase = AgentStepPhase.Reasoning, Thought = "子", AgentName = "researcher" });

        renderer.Lines.Should().ContainSingle(l => l.Contains("第 1 轮") && !l.Contains("researcher"));
        renderer.Lines.Should().ContainSingle(l => l.Contains("第 1 轮") && l.Contains("researcher"));
    }

    [Fact]
    public void OnStep_子代理给出最终答案_不消费主代理的活动流()
    {
        // 子代理的收尾步骤无权清空主代理的活动流：
        // 清掉的话，主代理已经流式输出的答案会被判定为“未输出过”而重复打印。
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnContentDelta("主代理的答案");
        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.FinalAnswer,
            FinalAnswer = "子代理的答案",
            AgentName = "researcher",
        });

        renderer.HasStreamedContent.Should().BeTrue();
        renderer.StreamedContent.Should().Be("主代理的答案");
    }

    [Fact]
    public void OnStep_最终答案与流式内容相同_不重复打印答案正文()
    {
        // 流式输出过的答案再打印一遍正文，用户会看到同一段文本出现两次。
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnContentDelta("答案");
        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.FinalAnswer,
            FinalAnswer = "答案",
        });

        renderer.Lines.Should().ContainSingle(l => l.Contains("结论")).Which.Should().Contain("已给出最终答案");
    }

    [Fact]
    public void OnStep_命名主代理的最终答案与流式内容相同_不重复打印答案正文()
    {
        // 主代理被显式命名时同样要去重：归属不影响增量通道的判定。
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnContentDelta("答案");
        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.FinalAnswer,
            FinalAnswer = "答案",
            AgentName = "main",
        });

        renderer.Lines.Should().ContainSingle(l => l.Contains("结论")).Which.Should().Contain("已给出最终答案");
    }

    [Fact]
    public void OnStep_子代理给出最终答案后_主代理的最终答案仍能去重()
    {
        // 这是子代理接入共享轨迹后最容易回归的一处：
        // 子代理先收尾，主代理随后收尾；两者共用一条活动流。
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnContentDelta("主代理的答案");
        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.FinalAnswer,
            FinalAnswer = "子代理的答案",
            AgentName = "researcher",
        });
        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.FinalAnswer,
            FinalAnswer = "主代理的答案",
        });

        // 子代理的答案完整打印（它的增量没有转发到渲染器），主代理的答案只补提示。
        renderer.Lines.Should().ContainSingle(l => l.Contains("结论") && l.Contains("子代理的答案"));
        renderer.Lines.Should().ContainSingle(l => l.Contains("结论") && l.Contains("已给出最终答案"));
    }

    [Fact]
    public void OnStep_行动步骤_清空上一次的中间流式内容()
    {
        // 模型调用产出工具调用时，流式文本是中间产物：
        // 留着会与下一次调用的文本混在一起，让最终答案的比对失真。
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnContentDelta("让我查一下");
        renderer.OnStep(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.Action,
            ToolName = "web_search",
            ArgumentsJson = "{}",
        });

        renderer.HasStreamedContent.Should().BeFalse();
        renderer.StreamedContent.Should().BeEmpty();
    }

    [Fact]
    public void OnEvent_重试事件_实时提示并收集事件()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));

        renderer.OnEvent(new TraceEvent
        {
            Type = TraceEventType.ModelRetry,
            Timestamp = DateTimeOffset.UtcNow,
            ErrorName = "model_rate_limited",
            Attempt = 1,
        });

        renderer.Events.Should().HaveCount(1);
        renderer.Lines.Should().ContainSingle().Which.Should().Contain("重试");
    }

    [Fact]
    public void Reset_清空事件与已渲染行()
    {
        var renderer = new ConsoleRenderer(Options.Create(new TracingOptions()));
        renderer.OnStep(new AgentStep { Iteration = 0, Phase = AgentStepPhase.Reasoning, Thought = "一" });
        renderer.OnEvent(new TraceEvent { Type = TraceEventType.TurnStart, Timestamp = DateTimeOffset.UtcNow });

        renderer.Reset();

        renderer.Lines.Should().BeEmpty();
        renderer.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData(5, "5ms")]
    [InlineData(1500, "1.50s")]
    public void FormatDuration_按量级选择单位(int milliseconds, string expected)
    {
        ConsoleRenderer.FormatDuration(TimeSpan.FromMilliseconds(milliseconds)).Should().Be(expected);
    }
}
