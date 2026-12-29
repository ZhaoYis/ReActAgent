using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Sessions;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 锁定 Agent 生命周期的行为特征。
/// </summary>
/// <remarks>
/// 这些用例描述的是"重构前就已经如此"的行为，
/// 用来保护把执行骨架抽到基类时不改变对外语义。
/// </remarks>
public sealed class AgentLifecycleTests
{
    [Fact]
    public async Task ResumeAsync_会话已有系统消息_沿用旧消息不重新拼装()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var model = new ScriptedChatModel().EnqueueText("答案一").EnqueueText("答案二");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            sessions: store);

        await agent.ResumeAsync("s", "问题一");

        var first = await store.GetOrCreateAsync("s");
        var systemMessage = first.Messages.First(m => m.Role == ChatRole.System);

        await agent.ResumeAsync("s", "问题二");

        var second = await store.GetOrCreateAsync("s");

        // 会话里保存的系统消息优先沿用：多轮之间系统提示词保持稳定。
        second.Messages.Count(m => m.Role == ChatRole.System).Should().Be(1);
        second.Messages.First(m => m.Role == ChatRole.System).Content.Should().Be(systemMessage.Content);
    }

    [Fact]
    public async Task ResumeAsync_正常收敛_结果携带用量轮次会话与费用()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var model = new ScriptedChatModel().EnqueueText("答案");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            sessions: store,
            costEstimator: new CostEstimator(Options.Create(new PricingOptions())));

        var result = await agent.ResumeAsync("s", "问题");

        result.Content.Should().Be("答案");
        result.Iterations.Should().Be(1);
        result.SessionId.Should().Be("s");
        result.Steps.Should().NotBeEmpty();

        // 脚本化模型不报告用量：用量汇总为零。
        result.Usage.Should().NotBeNull();
        result.Usage!.TotalTokens.Should().Be(0);

        // 模型名未知时没有单价可用，不给出费用估算。
        result.EstimatedCost.Should().BeNull();
    }

    [Fact]
    public async Task RunAsync_正常收敛_轨迹事件按开始到结束排列()
    {
        var sink = new MemoryTraceSink();
        var model = new ScriptedChatModel().EnqueueText("答案");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            trace: sink);

        await agent.RunAsync("问题");

        var types = sink.Events.Select(e => e.Type).ToArray();

        types.First().Should().Be(TraceEventType.TurnStart);
        types.Last().Should().Be(TraceEventType.TurnEnd);
        types.Should().Contain(TraceEventType.ModelCall);
    }

    [Fact]
    public async Task ResumeAsync_含工具调用_助手与观测消息一并提交进会话()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var model = new ScriptedChatModel()
            .EnqueueToolCall("echo", "{}")
            .EnqueueText("完成");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            sessions: store);

        await agent.ResumeAsync("s", "问题");

        var session = await store.GetOrCreateAsync("s");

        // 追加的消息经基类入口落进同一份历史，顺序为助手消息、工具观测、最终答案。
        session.Messages.Should().Contain(m => m.Role == ChatRole.Assistant && m.ToolCalls.Count > 0);
        session.Messages.Should().Contain(m => m.Role == ChatRole.Tool);
        session.Messages.Last().Role.Should().Be(ChatRole.Assistant);
    }
}
