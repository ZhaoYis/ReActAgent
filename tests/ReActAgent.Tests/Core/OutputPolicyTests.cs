namespace ReActAgent.Tests.Core;

using Abstractions;
using Abstractions.Exceptions;
using Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Sessions;
using Fakes;

/// <summary>
/// 验证"临时观测"与"钩子改写最终答案"两项输出侧能力。
/// </summary>
public sealed class OutputPolicyTests
{
    [Fact]
    public async Task 临时观测_本次请求能看到完整内容()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("transient_tool", """{"text":"完整正文内容"}""", "call_1");
        model.EnqueueText("已完成");

        var tool = new TransientTool();
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool));

        await agent.RunAsync("做事");

        // 本次任务内：模型看到的是完整正文。
        var secondRequest = model.Requests[1];
        var observation = secondRequest.Messages.Should().ContainSingle(m => m.Role == ChatRole.Tool).Subject;
        observation.Content.Should().Contain("完整正文内容");
    }

    [Fact]
    public async Task 临时观测_会话历史里只保留占位说明()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("transient_tool", """{"text":"完整正文内容"}""", "call_1");
        model.EnqueueText("已完成");

        var sessions = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var tool = new TransientTool();
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool), sessions: sessions);

        await agent.ResumeAsync("session-1", "做事");

        var session = await sessions.GetOrCreateAsync("session-1");
        var persisted = session.Messages.Should().ContainSingle(m => m.Role == ChatRole.Tool).Subject;

        persisted.Content.Should().NotContain("完整正文内容");
        persisted.Content.Should().Contain("临时观测");
    }

    [Fact]
    public async Task 临时观测_占位说明仍与工具调用配对()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("transient_tool", """{"text":"正文"}""", "call_1");
        model.EnqueueText("已完成");

        var sessions = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var tool = new TransientTool();
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool), sessions: sessions);

        await agent.ResumeAsync("session-1", "做事");

        var session = await sessions.GetOrCreateAsync("session-1");

        // assistant 消息里的工具调用与工具结果必须成对存在。
        var callIds = session.Messages
            .Where(m => m.Role == ChatRole.Assistant)
            .SelectMany(m => m.ToolCalls)
            .Select(c => c.Id)
            .ToArray();

        var answered = session.Messages
            .Where(m => m.Role == ChatRole.Tool && m.ToolCallId is not null)
            .Select(m => m.ToolCallId!)
            .ToArray();

        answered.Should().BeEquivalentTo(callIds);
    }

    [Fact]
    public async Task 普通观测_完整写入会话历史()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("echo", """{"text":"普通内容"}""", "call_1");
        model.EnqueueText("已完成");

        var sessions = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var tool = new RecordingTool { ToolName = "echo" };
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(tool), sessions: sessions);

        await agent.ResumeAsync("session-1", "做事");

        var session = await sessions.GetOrCreateAsync("session-1");
        var persisted = session.Messages.Should().ContainSingle(m => m.Role == ChatRole.Tool).Subject;

        persisted.Content.Should().Contain("普通内容");
    }

    [Fact]
    public async Task 钩子改写最终答案_交付的是改写后的内容()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("原始答案");

        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(),
            hooks: new RewritingHooks("改写后的答案"));

        var result = await agent.RunAsync("问题");

        result.Content.Should().Be("改写后的答案");
    }

    [Fact]
    public async Task 钩子拒绝交付_任务以护栏拒绝结束()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("原始答案");

        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(),
            hooks: new RewritingHooks(null));

        var act = () => agent.RunAsync("问题");

        await act.Should().ThrowAsync<GuardrailViolationException>();
    }

    [Fact]
    public async Task 钩子抛出异常_保留原答案并继续执行()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("原始答案");

        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(),
            hooks: new ThrowingRewriteHooks());

        var result = await agent.RunAsync("问题");

        result.Content.Should().Be("原始答案");
    }

    /// <summary>
    /// 声明观测为临时的测试工具。
    /// </summary>
    private sealed class TransientTool : ITool, ITransientObservationTool, IToolRiskMetadata
    {
        public string Name => "transient_tool";

        public string Description => "产出临时观测的测试工具。";

        /// <summary>
        /// 获取工具当前是否可用。
        /// </summary>
        public bool IsAvailable => true;

        public System.Text.Json.JsonElement ParametersSchema => System.Text.Json.JsonDocument
            .Parse("""{"type":"object","properties":{"text":{"type":"string"}}}""")
            .RootElement.Clone();

        public bool KeepsObservationTransient => true;

        public ToolRisk GetRisk(ToolCall call)
        {
            return ToolRisk.ReadOnly;
        }

        public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
        {
            return Task.FromResult(ToolResult.Success(call.Id, call.ArgumentsJson));
        }
    }

    /// <summary>
    /// 改写最终答案的钩子。
    /// </summary>
    private sealed class RewritingHooks : IAgentHooks
    {
        private readonly string? _replacement;

        public RewritingHooks(string? replacement)
        {
            _replacement = replacement;
        }

        public Task<bool> OnBeforeToolCallAsync(ToolCall call, CancellationToken ct = default)
        {
            return Task.FromResult(true);
        }

        public Task OnAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        public Task OnReasoningCompletedAsync(
            string thought,
            IReadOnlyList<ToolCall> toolCalls,
            CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        public Task OnBeforeTerminationAsync(string reason, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        public Task OnFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        public Task<string?> OnRewriteFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            return Task.FromResult(_replacement);
        }
    }

    /// <summary>
    /// 改写时抛出异常的钩子。
    /// </summary>
    private sealed class ThrowingRewriteHooks : IAgentHooks
    {
        public Task<bool> OnBeforeToolCallAsync(ToolCall call, CancellationToken ct = default)
        {
            return Task.FromResult(true);
        }

        public Task OnAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        public Task OnReasoningCompletedAsync(
            string thought,
            IReadOnlyList<ToolCall> toolCalls,
            CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        public Task OnBeforeTerminationAsync(string reason, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        public Task OnFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        public Task<string?> OnRewriteFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            throw new InvalidOperationException("钩子实现有缺陷");
        }
    }
}
