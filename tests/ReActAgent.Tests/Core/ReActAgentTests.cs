using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Core;
using ReActAgent.Core.Reasoning;

namespace ReActAgent.Tests.Core;

public sealed class ReActAgentTests
{
    [Fact]
    public async Task RunAsync_模型直接给出答案_返回最终答案且不调用工具()
    {
        var model = new ScriptedChatModel().EnqueueText("你好，有什么可以帮你？");
        var tool = new RecordingTool();
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool), new AgentOptions { Stream = false });

        var result = await agent.RunAsync("你好");

        result.Content.Should().Be("你好，有什么可以帮你？");
        result.Iterations.Should().Be(1);
        tool.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_模型请求工具_执行工具并把观测回喂模型()
    {
        var model = new ScriptedChatModel()
            .EnqueueToolCall("echo", """{"text":"x"}""", "call_1")
            .EnqueueText("结果是 x");
        var tool = new RecordingTool { Result = "echo:x" };
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool), new AgentOptions { Stream = false });

        var result = await agent.RunAsync("复述 x");

        tool.Calls.Should().HaveCount(1);
        tool.Calls[0].FunctionName.Should().Be("echo");
        result.Content.Should().Be("结果是 x");

        model.Requests.Should().HaveCount(2);
        model.Requests[1].Messages.Should().Contain(m => m.Role == ChatRole.Tool && m.Content == "echo:x");
        model.Requests[1].Messages.Should().Contain(m => m.Role == ChatRole.Assistant);
    }

    [Fact]
    public async Task RunAsync_工具抛出异常_转为错误观测且循环继续()
    {
        var model = new ScriptedChatModel()
            .EnqueueToolCall("echo", "{}")
            .EnqueueText("工具失败了，我换一个说法");
        var tool = new RecordingTool { Failure = new InvalidOperationException("磁盘满了") };
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool), new AgentOptions { Stream = false });

        var result = await agent.RunAsync("触发失败");

        result.Content.Should().Be("工具失败了，我换一个说法");

        var observation = model.Requests[1].Messages.Single(m => m.Role == ChatRole.Tool);
        observation.Content.Should().Contain("磁盘满了");
        result.Steps.Should().Contain(s => s.Phase == AgentStepPhase.Observation && s.IsError);
    }

    [Fact]
    public async Task RunAsync_工具不存在_转为错误观测且循环继续()
    {
        var model = new ScriptedChatModel()
            .EnqueueToolCall("missing_tool", "{}")
            .EnqueueText("好的");
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(new RecordingTool()), new AgentOptions { Stream = false });

        var result = await agent.RunAsync("调用不存在的工具");

        result.Content.Should().Be("好的");
        model.Requests[1].Messages.Single(m => m.Role == ChatRole.Tool).Content.Should().Contain("未找到");
    }

    [Fact]
    public async Task RunAsync_达到迭代上限_抛出MaxIterationsExceededException并携带轨迹()
    {
        var model = new ScriptedChatModel()
            .EnqueueToolCall("echo", "{}")
            .EnqueueToolCall("echo", "{}")
            .EnqueueToolCall("echo", "{}");
        var tool = new RecordingTool { Result = "ok" };
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(tool),
            new AgentOptions { Stream = false, MaxIterations = 2 });

        var act = async () => await agent.RunAsync("一直调用工具");

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.MaxIterationsExceededException>();
        exception.Which.MaxIterations.Should().Be(2);
        exception.Which.Steps.Should().NotBeEmpty();
        tool.Calls.Should().HaveCount(2);
    }

    [Fact]
    public async Task RunAsync_流式模式_聚合tool_call分片后才执行工具()
    {
        var multi = new MultiTurnModel(
            new ScriptedChatModel().EnqueueChunks(
                new ChatResponseChunk { ContentDelta = "我" },
                new ChatResponseChunk { ContentDelta = "来调用工具" },
                new ChatResponseChunk
                {
                    ToolCallDeltas =
                    [
                        new ToolCallDelta { Index = 0, Id = "call_1", FunctionName = "echo" },
                        new ToolCallDelta { Index = 0, ArgumentsDelta = "{\"text\":" },
                        new ToolCallDelta { Index = 0, ArgumentsDelta = "\"hi\"}" },
                    ],
                },
                new ChatResponseChunk { FinishReason = FinishReason.ToolCalls }),
            new ScriptedChatModel().EnqueueChunks(
                new ChatResponseChunk { ContentDelta = "完成" },
                new ChatResponseChunk { FinishReason = FinishReason.Stop }));

        var tool = new RecordingTool { Result = "echo:hi" };
        var agent = TestAgentFactory.Create(multi, ToolRegistryBuilder.Build(tool), new AgentOptions { Stream = true });

        var result = await agent.RunAsync("流式调用");

        tool.Calls.Should().HaveCount(1);
        tool.Calls[0].ArgumentsJson.Should().Be("{\"text\":\"hi\"}");
        result.Content.Should().Be("完成");
    }

    [Fact]
    public async Task RunAsync_文本模式_解析Action并执行工具()
    {
        var model = new ScriptedChatModel()
            .EnqueueText("Thought: 需要复述\nAction: echo\nAction Input: {\"text\":\"abc\"}")
            .EnqueueText("Final Answer: 好的，abc");
        var tool = new RecordingTool { Result = "echo:abc" };
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(tool),
            new AgentOptions { Stream = false },
            ReActMode.Textual);

        var result = await agent.RunAsync("复述 abc");

        tool.Calls.Should().HaveCount(1);
        tool.Calls[0].FunctionName.Should().Be("echo");
        tool.Calls[0].ArgumentsJson.Should().Contain("abc");
        result.Content.Should().Be("好的，abc");
    }

    [Fact]
    public async Task RunAsync_文本模式未遵守格式_回填纠正提示后继续()
    {
        var model = new ScriptedChatModel()
            .EnqueueText("我不知道该用什么格式回复")
            .EnqueueText("Final Answer: 明白了");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            ReActMode.Textual);

        var result = await agent.RunAsync("随便说点什么");

        result.Content.Should().Be("明白了");
        model.Requests.Should().HaveCount(2);
        model.Requests[1].Messages.Should().Contain(m => m.Content.Contains("未能被解析", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ResumeAsync_传入相同会话标识_第二次请求带上历史消息()
    {
        var store = new ReActAgent.Core.Sessions.InMemorySessionStore();
        var model = new ScriptedChatModel()
            .EnqueueText("第一个回答")
            .EnqueueText("第二个回答");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            ReActMode.NativeToolCall,
            sessions: store);

        await agent.ResumeAsync("session-1", "第一个问题");
        await agent.ResumeAsync("session-1", "第二个问题");

        model.Requests[1].Messages.Should().Contain(m => m.Role == ChatRole.User && m.Content == "第一个问题");
        model.Requests[1].Messages.Should().Contain(m => m.Role == ChatRole.Assistant && m.Content == "第一个回答");
    }

    [Fact]
    public async Task RunAsync_工具输出超长_截断后回喂模型()
    {
        var model = new ScriptedChatModel()
            .EnqueueToolCall("echo", "{}")
            .EnqueueText("完成");
        var tool = new RecordingTool { Result = new string('x', 10_000) };
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(tool),
            new AgentOptions { Stream = false, MaxToolOutputChars = 100 });

        await agent.RunAsync("触发截断");

        var observation = model.Requests[1].Messages.Single(m => m.Role == ChatRole.Tool);
        observation.Content.Length.Should().BeLessThan(200);
        observation.Content.Should().Contain("已截断");
    }

    [Fact]
    public async Task RunAsync_任务预算耗尽_抛出AgentTimeoutException()
    {
        var model = new BlockingChatModel();
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false, TaskTimeout = TimeSpan.FromMilliseconds(50) });

        var act = async () => await agent.RunAsync("触发超时");

        var exception = await act.Should().ThrowAsync<AgentTimeoutException>();
        exception.Which.Timeout.Should().Be(TimeSpan.FromMilliseconds(50));
    }

    [Fact]
    public async Task RunAsync_用户主动取消_抛出OperationCanceledException而非超时异常()
    {
        var model = new BlockingChatModel();
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false, TaskTimeout = TimeSpan.FromMinutes(10) });

        using var cts = new CancellationTokenSource();
        var act = async () => await agent.RunAsync("触发取消", cts.Token);

        cts.CancelAfter(TimeSpan.FromMilliseconds(50));

        // AgentTimeoutException 不继承 OperationCanceledException，
        // 因此该断言成立即说明用户取消没有被误判成任务超时。
        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
