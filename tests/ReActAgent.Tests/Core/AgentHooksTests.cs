namespace ReActAgent.Tests.Core;

using ReActAgent.Core;
using ReActAgent.Core.Execution;

/// <summary>
/// 验证生命周期钩子的调用时机、拦截能力与异常降级。
/// </summary>
public sealed class AgentHooksTests
{
    [Fact]
    public async Task RunAsync_默认钩子_流程不受影响()
    {
        var model = new ScriptedChatModel().EnqueueText("回答");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false });

        var result = await agent.RunAsync("问题");

        result.Content.Should().Be("回答");
    }

    [Fact]
    public async Task RunAsync_钩子拒绝工具调用_工具不执行且转为错误观测()
    {
        var model = new ScriptedChatModel()
            .EnqueueToolCall("echo", "{}")
            .EnqueueText("工具被拒绝了");
        var tool = new RecordingTool();
        var hooks = new RecordingHooks { RejectToolCall = true };
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(tool),
            new AgentOptions { Stream = false },
            hooks: hooks);

        var result = await agent.RunAsync("问题");

        tool.Calls.Should().BeEmpty();
        result.Content.Should().Be("工具被拒绝了");

        var observation = model.Requests[1].Messages.Single(m => m.Role == ChatRole.Tool);
        observation.Content.Should().Contain("被宿主钩子拒绝");
    }

    [Fact]
    public async Task RunAsync_钩子放行工具调用_工具正常执行()
    {
        var model = new ScriptedChatModel()
            .EnqueueToolCall("echo", "{}")
            .EnqueueText("完成");
        var tool = new RecordingTool { Result = "ok" };
        var hooks = new RecordingHooks();
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(tool),
            new AgentOptions { Stream = false },
            hooks: hooks);

        await agent.RunAsync("问题");

        tool.Calls.Should().HaveCount(1);
        hooks.AfterToolCalls.Should().HaveCount(1);
    }

    [Fact]
    public async Task RunAsync_钩子被调用_顺序符合约定()
    {
        var model = new ScriptedChatModel()
            .EnqueueToolCall("echo", "{}")
            .EnqueueText("完成");
        var hooks = new RecordingHooks();
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            hooks: hooks);

        await agent.RunAsync("问题");

        hooks.Events.Should().ContainInOrder(
            "reasoning",
            "before_tool",
            "after_tool",
            "reasoning",
            "termination",
            "final_answer");
    }

    [Fact]
    public async Task RunAsync_钩子抛出异常_流程继续且不抛出异常()
    {
        var model = new ScriptedChatModel().EnqueueText("回答");
        var hooks = new ThrowingHooks();
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            hooks: hooks);

        var result = await agent.RunAsync("问题");

        result.Content.Should().Be("回答");
    }

    [Fact]
    public async Task RunAsync_前置钩子抛出异常且FailClosed_工具调用被拒绝()
    {
        var model = new ScriptedChatModel()
            .EnqueueToolCall("echo", "{}")
            .EnqueueText("工具被拒绝了");
        var tool = new RecordingTool();
        var hooks = new ThrowingHooks();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(hooks, Options.Create(new AgentHooksOptions { FailClosed = true }), null, null, null),
            hooks);

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }
        ]);

        tool.Calls.Should().BeEmpty();
        results[0].IsError.Should().BeTrue();
        results[0].ErrorName.Should().Be(ToolErrorNames.DeniedByHook);
    }

    private sealed class RecordingHooks : IAgentHooks
    {
        public List<string> Events { get; } = [];

        public List<ToolCall> AfterToolCalls { get; } = [];

        public bool RejectToolCall { get; init; }

        public Task<bool> OnBeforeToolCallAsync(ToolCall call, CancellationToken ct = default)
        {
            Events.Add("before_tool");
            return Task.FromResult(!RejectToolCall);
        }

        public Task OnAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct = default)
        {
            Events.Add("after_tool");
            AfterToolCalls.Add(call);
            return Task.CompletedTask;
        }

        public Task OnReasoningCompletedAsync(
            string thought,
            IReadOnlyList<ToolCall> toolCalls,
            CancellationToken ct = default)
        {
            Events.Add("reasoning");
            return Task.CompletedTask;
        }

        public Task OnBeforeTerminationAsync(string reason, CancellationToken ct = default)
        {
            Events.Add("termination");
            return Task.CompletedTask;
        }

        public Task OnFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            Events.Add("final_answer");
            return Task.CompletedTask;
        }

        public Task<string?> OnRewriteFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            Events.Add("rewrite_final_answer");
            return Task.FromResult<string?>(answer);
        }
    }

    private sealed class ThrowingHooks : IAgentHooks
    {
        public Task<bool> OnBeforeToolCallAsync(ToolCall call, CancellationToken ct = default)
        {
            throw new InvalidOperationException("钩子实现有缺陷");
        }

        public Task OnAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct = default)
        {
            throw new InvalidOperationException("钩子实现有缺陷");
        }

        public Task OnReasoningCompletedAsync(
            string thought,
            IReadOnlyList<ToolCall> toolCalls,
            CancellationToken ct = default)
        {
            throw new InvalidOperationException("钩子实现有缺陷");
        }

        public Task OnBeforeTerminationAsync(string reason, CancellationToken ct = default)
        {
            throw new InvalidOperationException("钩子实现有缺陷");
        }

        public Task OnFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            throw new InvalidOperationException("钩子实现有缺陷");
        }

        public Task<string?> OnRewriteFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            throw new InvalidOperationException("钩子实现有缺陷");
        }
    }
}
