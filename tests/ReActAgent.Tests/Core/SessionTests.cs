using ReActAgent.Core.Sessions;

namespace ReActAgent.Tests.Core;

public sealed class SessionTests
{
    [Fact]
    public async Task GetOrCreateAsync_首次调用_返回空会话()
    {
        var store = new InMemorySessionStore();

        var session = await store.GetOrCreateAsync("s1");

        session.SessionId.Should().Be("s1");
        session.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_多次更新_消息累加而不是覆盖()
    {
        var store = new InMemorySessionStore();

        await store.UpdateAsync("s1", s => s with { Messages = [.. s.Messages, ChatMessage.User("一")] });
        var updated = await store.UpdateAsync("s1", s => s with { Messages = [.. s.Messages, ChatMessage.User("二")] });

        updated.Messages.Should().HaveCount(2);
        updated.Messages[0].Content.Should().Be("一");
        updated.Messages[1].Content.Should().Be("二");
    }

    [Fact]
    public async Task UpdateAsync_并发更新_不丢失消息()
    {
        var store = new InMemorySessionStore();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(i =>
            store.UpdateAsync("s1", s => s with { Messages = [.. s.Messages, ChatMessage.User($"m{i}")] })));

        var session = await store.GetOrCreateAsync("s1");
        session.Messages.Should().HaveCount(20);
    }

    [Fact]
    public async Task SaveAsync_超出单会话上限_只保留最近的消息()
    {
        var store = new InMemorySessionStore(maxSessions: 10, maxMessagesPerSession: 3, timeToLive: TimeSpan.Zero);

        var messages = Enumerable.Range(0, 10).Select(i => ChatMessage.User($"m{i}")).ToList();
        await store.SaveAsync(new AgentSession { SessionId = "s1", Messages = messages });

        var session = await store.GetOrCreateAsync("s1");

        session.Messages.Should().HaveCount(3);
        session.Messages[^1].Content.Should().Be("m9");
    }

    [Fact]
    public async Task RemoveAsync_删除已存在会话_返回true()
    {
        var store = new InMemorySessionStore();
        await store.GetOrCreateAsync("s1");

        (await store.RemoveAsync("s1")).Should().BeTrue();
        (await store.ListSessionIdsAsync()).Should().BeEmpty();
    }
}
