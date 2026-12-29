namespace ReActAgent.Tests.Behavior;

using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Sessions;
using ReActAgent.Tests.Fakes;

/// <summary>
/// 行为级回归网：用脚本化模型跑完整循环，断言"Agent 实际做了什么"，
/// 而不只是"某个函数返回了什么"。
/// </summary>
/// <remarks>
/// 这层用例的价值在于：提示词措辞、解析容错、裁剪边界、终止策略组合等
/// 最容易回归的行为改动，在这里会被立刻看见。
/// </remarks>
public sealed class BehaviorRegressionTests
{
    [Fact]
    public async Task 原生模式_请求工具后给出最终答案_工具收到参数且结果被回喂()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("echo", """{"text":"你好"}""", "call_1");
        model.EnqueueText("已经查到结果。");

        var tool = new RecordingTool { ToolName = "echo" };
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool));

        var result = await agent.RunAsync("查一下");

        tool.Calls.Should().HaveCount(1);
        tool.Calls[0].ArgumentsJson.Should().Contain("你好");
        result.Content.Should().Be("已经查到结果。");

        // 观测必须回喂给模型：第二次请求里应带有 tool 消息。
        var secondRequest = model.Requests[1];
        secondRequest.Messages.Should().Contain(m => m.Role == ChatRole.Tool);
    }

    [Fact]
    public async Task 原生模式_一次请求两个工具_两个工具都被执行()
    {
        var model = new ScriptedChatModel();
        model.Enqueue(new ChatResponse
        {
            Content = string.Empty,
            ToolCalls =
            [
                new ToolCall { Id = "call_1", FunctionName = "first", ArgumentsJson = """{"a":1}""" },
                new ToolCall { Id = "call_2", FunctionName = "second", ArgumentsJson = """{"b":2}""" },
            ],
        });
        model.EnqueueText("两个工具都完成了。");

        var first = new RecordingTool { ToolName = "first" };
        var second = new RecordingTool { ToolName = "second" };
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(first, second));

        var result = await agent.RunAsync("并行做两件事");

        first.Calls.Should().HaveCount(1);
        second.Calls.Should().HaveCount(1);
        result.Content.Should().Be("两个工具都完成了。");
    }

    [Fact]
    public async Task 文本模式_解析行动并执行_最终答案来自FinalAnswer段()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("Thought: 需要回显\nAction: echo\nAction Input: {\"text\":\"hi\"}");
        model.EnqueueText("Thought: 已经完成\nFinal Answer: 回显结果是 hi");

        var tool = new RecordingTool { ToolName = "echo" };
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(tool),
            mode: ReActMode.Textual);

        var result = await agent.RunAsync("回显 hi");

        tool.Calls.Should().HaveCount(1);
        result.Content.Should().Be("回显结果是 hi");
    }

    [Fact]
    public async Task 文本模式_输出无法解析_回填格式纠正提示并继续()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("这是一段没有任何约定的内容");
        model.EnqueueText("Final Answer: 纠正之后给出的答案");

        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(),
            mode: ReActMode.Textual);

        var result = await agent.RunAsync("随便说点什么");

        result.Content.Should().Be("纠正之后给出的答案");
        model.Requests[1].Messages.Should().Contain(m => m.Content.Contains("未能被解析"));
    }

    [Fact]
    public async Task 工具连续失败_达到上限_循环提前终止()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("echo", """{"text":"a"}""", "call_1");
        model.EnqueueToolCall("echo", """{"text":"b"}""", "call_2");
        model.EnqueueToolCall("echo", """{"text":"c"}""", "call_3");

        var tool = new RecordingTool { ToolName = "echo", Failure = new InvalidOperationException("工具坏了") };
        var options = new AgentOptions { MaxConsecutiveErrors = 2 };

        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool), options);

        var result = await agent.RunAsync("反复失败");

        tool.Calls.Should().HaveCount(2);
        result.Steps.Should().Contain(s => s.Phase == AgentStepPhase.Observation && s.IsError);
    }

    [Fact]
    public async Task 上下文裁剪_长历史被裁剪_发往模型的消息仍保持工具调用配对()
    {
        var model = new ScriptedChatModel();
        var tool = new RecordingTool { ToolName = "echo" };

        for (var i = 0; i < 4; i++)
        {
            model.EnqueueToolCall("echo", """{"text":"a"}""", $"call_{i}");
            model.EnqueueText($"第 {i} 轮答案，这是一段用于把上下文撑大的中文内容。");
        }

        var sessions = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var options = new AgentOptions { MaxContextChars = 200 };

        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool), options, sessions: sessions);

        for (var i = 0; i < 4; i++)
        {
            await agent.ResumeAsync("session-1", $"第 {i} 轮问题，这是一段用于把上下文撑大的中文内容。");
        }

        var lastRequest = model.Requests[^1];

        // 裁剪后仍必须满足：每条 tool 消息都有对应的 assistant 工具调用请求。
        var answered = lastRequest.Messages
            .Where(m => m.Role == ChatRole.Tool && m.ToolCallId is not null)
            .Select(m => m.ToolCallId!)
            .ToHashSet();

        foreach (var message in lastRequest.Messages.Where(m => m.Role == ChatRole.Assistant))
        {
            foreach (var call in message.ToolCalls)
            {
                answered.Should().Contain(call.Id);
            }
        }
    }

    [Fact]
    public async Task 轨迹事件_覆盖模型调用与工具结果_可被外部消费()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("echo", """{"text":"a"}""", "call_1");
        model.EnqueueText("完成");

        var sink = new MemoryTraceSink();
        var tool = new RecordingTool { ToolName = "echo" };
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool), trace: sink);

        await agent.RunAsync("做事");

        sink.Events.Should().Contain(e => e.Type == TraceEventType.ToolCall && e.Name == "echo");
        sink.Events.Should().Contain(e => e.Type == TraceEventType.ToolResult && e.Name == "echo");
        sink.Events.Should().Contain(e => e.Type == TraceEventType.TurnEnd);
    }
}
