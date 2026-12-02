using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证内存轨迹输出的记录与清理行为。
/// </summary>
public sealed class MemoryTraceSinkTests
{
    [Fact]
    public void OnStep_记录步骤_按产生顺序返回()
    {
        var sink = new MemoryTraceSink();

        sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.Action, ToolName = "calculator" });
        sink.OnStep(new AgentStep { Iteration = 2, Phase = AgentStepPhase.FinalAnswer, FinalAnswer = "答案" });

        sink.Steps.Should().HaveCount(2);
        sink.Steps[0].ToolName.Should().Be("calculator");
        sink.Steps[1].FinalAnswer.Should().Be("答案");
    }

    [Fact]
    public void OnContentDelta_多次调用_内容按顺序拼接()
    {
        var sink = new MemoryTraceSink();

        sink.OnContentDelta("你好");
        sink.OnContentDelta("，世界");

        sink.Content.Should().Be("你好，世界");
    }

    [Fact]
    public void OnContentDelta_内容为空_不改变已有内容()
    {
        var sink = new MemoryTraceSink();
        sink.OnContentDelta("你好");

        sink.OnContentDelta(string.Empty);

        sink.Content.Should().Be("你好");
    }

    [Fact]
    public void Clear_清空已记录内容_步骤与内容都归零()
    {
        var sink = new MemoryTraceSink();
        sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer });
        sink.OnContentDelta("你好");
        sink.OnEvent(new TraceEvent { Type = TraceEventType.TurnStart, Timestamp = DateTimeOffset.UtcNow });

        sink.Clear();

        sink.Steps.Should().BeEmpty();
        sink.Events.Should().BeEmpty();
        sink.Content.Should().BeEmpty();
    }

    [Fact]
    public void OnEvent_记录事件_按产生顺序返回()
    {
        var sink = new MemoryTraceSink();

        sink.OnEvent(new TraceEvent { Type = TraceEventType.TurnStart, Timestamp = DateTimeOffset.UtcNow });
        sink.OnEvent(new TraceEvent { Type = TraceEventType.TurnEnd, Timestamp = DateTimeOffset.UtcNow });

        sink.Events.Should().HaveCount(2);
        sink.Events[0].Type.Should().Be(TraceEventType.TurnStart);
        sink.Events[1].Type.Should().Be(TraceEventType.TurnEnd);
    }
}
