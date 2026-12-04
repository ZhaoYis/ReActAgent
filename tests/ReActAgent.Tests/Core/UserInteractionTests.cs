namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Sessions;
using ReActAgent.Tests.Fakes;
using ReActAgent.Tools.BuiltIn;

/// <summary>
/// 验证"向用户提问 + 挂起/恢复"：模型提问后任务挂起，
/// 人工回答后从挂起点续跑，上下文不丢。
/// </summary>
public sealed class UserInteractionTests
{
    [Fact]
    public async Task 模型调用提问工具_任务挂起_结果带出问题()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("ask_user", """{"question":"你希望用哪种格式？"}""", "call_1");

        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(new AskUserTool()));

        var result = await agent.RunAsync("生成一份报告");

        result.State.Should().Be(AgentRunState.Suspended);
        result.PendingQuestion.Should().Be("你希望用哪种格式？");
        result.Content.Should().Be("你希望用哪种格式？");
    }

    [Fact]
    public async Task 挂起后提供回答_任务从挂起点续跑_模型收到该回答作为工具结果()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("ask_user", """{"question":"用哪种格式？"}""", "call_1");
        model.EnqueueText("已按 Markdown 输出。");

        var sessions = new InMemorySessionStore();
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new AskUserTool()),
            sessions: sessions);

        var suspended = await agent.ResumeAsync("session-1", "生成一份报告");

        suspended.State.Should().Be(AgentRunState.Suspended);

        var resumed = await agent.ResumeAsync("session-1", "用 Markdown");

        resumed.State.Should().Be(AgentRunState.Completed);
        resumed.Content.Should().Be("已按 Markdown 输出。");

        // 人工回答必须以工具结果的形式回到模型上下文，而不是新的用户消息。
        var lastRequest = model.Requests[^1];
        var toolMessage = lastRequest.Messages.Should().ContainSingle(m => m.Role == ChatRole.Tool).Subject;
        toolMessage.Content.Should().Be("用 Markdown");
        toolMessage.ToolCallId.Should().Be("call_1");
    }

    [Fact]
    public async Task 挂起期间_会话记录挂起状态与待回答的调用()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("ask_user", """{"question":"需要确认"}""", "call_1");

        var sessions = new InMemorySessionStore();
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new AskUserTool()),
            sessions: sessions);

        await agent.ResumeAsync("session-1", "开始");

        var session = await sessions.GetOrCreateAsync("session-1");

        session.State.Should().Be(AgentSessionState.Suspended);
        session.PendingToolCall.Should().NotBeNull();
        session.PendingToolCall!.Id.Should().Be("call_1");
    }

    [Fact]
    public async Task 恢复完成后_会话回到正常状态()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("ask_user", """{"question":"需要确认"}""", "call_1");
        model.EnqueueText("完成");

        var sessions = new InMemorySessionStore();
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new AskUserTool()),
            sessions: sessions);

        await agent.ResumeAsync("session-1", "开始");
        await agent.ResumeAsync("session-1", "确认");

        var session = await sessions.GetOrCreateAsync("session-1");

        session.State.Should().Be(AgentSessionState.Active);
        session.PendingToolCall.Should().BeNull();
    }

    [Fact]
    public async Task 无会话时挂起_自动补建会话_可以续跑()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("ask_user", """{"question":"需要确认"}""", "call_1");
        model.EnqueueText("完成");

        var sessions = new InMemorySessionStore();
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new AskUserTool()),
            sessions: sessions);

        var suspended = await agent.RunAsync("开始");

        suspended.State.Should().Be(AgentRunState.Suspended);
        suspended.SessionId.Should().NotBeNullOrEmpty();

        var resumed = await agent.ResumeAsync(suspended.SessionId!, "确认");

        resumed.State.Should().Be(AgentRunState.Completed);
        resumed.Content.Should().Be("完成");
    }

    [Fact]
    public async Task 提问工具未被调用_正常流程不受影响()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("直接给出的答案");

        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(new AskUserTool()));

        var result = await agent.RunAsync("问题");

        result.State.Should().Be(AgentRunState.Completed);
        result.Content.Should().Be("直接给出的答案");
    }

    [Fact]
    public async Task 提问工具问题为空_转为错误观测_不挂起()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("ask_user", """{"question":"  "}""", "call_1");
        model.EnqueueText("我自己想办法");

        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(new AskUserTool()));

        var result = await agent.RunAsync("问题");

        result.State.Should().Be(AgentRunState.Completed);
        result.Content.Should().Be("我自己想办法");
    }

    [Fact]
    public void 提问工具_问题为空_抛出工具执行异常()
    {
        var tool = new AskUserTool();

        var act = async () => await tool.ExecuteAsync(
            new ToolCall { Id = "c1", FunctionName = "ask_user", ArgumentsJson = """{"question":""}""" });

        act.Should().ThrowAsync<ToolExecutionException>();
    }

    [Fact]
    public void 提问工具_问题有效_抛出需要人工输入的异常()
    {
        var tool = new AskUserTool();

        var act = async () => await tool.ExecuteAsync(
            new ToolCall { Id = "c1", FunctionName = "ask_user", ArgumentsJson = """{"question":"哪个？"}""" });

        act.Should().ThrowAsync<UserInputRequiredException>().WithMessage("*哪个？*");
    }
}
