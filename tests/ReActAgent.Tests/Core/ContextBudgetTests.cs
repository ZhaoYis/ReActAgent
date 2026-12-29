namespace ReActAgent.Tests.Core;

using ReActAgent.Core;
using ReActAgent.Core.Sessions;

/// <summary>
/// 验证上下文预算裁剪在 Agent 主循环中的行为。
/// </summary>
public sealed class ContextBudgetTests
{
    [Fact]
    public async Task ResumeAsync_上下文超出预算_模型收到裁剪后的历史但会话保留完整内容()
    {
        var sessions = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var model = new ScriptedChatModel().EnqueueText("好的");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false, MaxContextChars = 200 },
            sessions: sessions);

        await sessions.UpdateAsync("s1", session => session with
        {
            Messages =
            [
                ChatMessage.System("系统提示词"),
                ChatMessage.User(new string('a', 300)),
                ChatMessage.Assistant(new string('b', 300)),
                ChatMessage.User(new string('c', 300)),
                ChatMessage.Assistant(new string('d', 300)),
            ],
        });

        await agent.ResumeAsync("s1", "当前问题");

        var request = model.Requests[0];

        // 模型看到的上下文被裁剪到预算之内。
        request.Messages.Should().HaveCountLessThan(6);

        // 会话里仍保存完整历史：裁剪只作用于发往模型的视图。
        var stored = await sessions.GetOrCreateAsync("s1");
        stored.Messages.Should().HaveCount(7);
    }

    [Fact]
    public async Task ResumeAsync_未设置预算_模型收到完整历史()
    {
        var sessions = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var model = new ScriptedChatModel().EnqueueText("好的");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            sessions: sessions);

        await sessions.UpdateAsync("s1", session => session with
        {
            Messages =
            [
                ChatMessage.System("系统提示词"),
                ChatMessage.User(new string('a', 300)),
                ChatMessage.Assistant(new string('b', 300)),
            ],
        });

        await agent.ResumeAsync("s1", "当前问题");

        model.Requests[0].Messages.Should().HaveCount(5);
    }
}
