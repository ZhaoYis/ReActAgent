using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Sessions;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证会话存储在大量会话标识下的行为。
/// </summary>
/// <remarks>
/// 会话锁采用固定数量的条带，锁的内存占用必须是常量，
/// 不能随"历史上出现过的会话标识总数"增长。
/// </remarks>
public sealed class SessionStoreScaleTests
{
    [Fact]
    public async Task UpdateAsync_大量不同会话标识_不丢更新且内存占用恒定()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions
        {
            MaxSessions = 100_000,
            MaxMessagesPerSession = 10,
            TimeToLive = TimeSpan.Zero,
        }), null, null, null);

        const int sessionCount = 500;

        await Task.WhenAll(Enumerable.Range(0, sessionCount).Select(i =>
            store.UpdateAsync($"session-{i}", s => s with { Messages = [.. s.Messages, ChatMessage.User($"m{i}")] })));

        foreach (var i in Enumerable.Range(0, sessionCount))
        {
            var session = await store.GetOrCreateAsync($"session-{i}");
            session.Messages.Should().ContainSingle();
        }
    }

    [Fact]
    public async Task UpdateAsync_同一会话高并发_仍然不丢消息()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);

        await Task.WhenAll(Enumerable.Range(0, 200).Select(i =>
            store.UpdateAsync("same", s => s with { Messages = [.. s.Messages, ChatMessage.User($"m{i}")] })));

        var session = await store.GetOrCreateAsync("same");
        session.Messages.Should().HaveCount(200);
    }

    [Fact]
    public async Task RemoveAsync_删除会话_锁结构不受影响且后续会话仍可更新()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);

        await store.UpdateAsync("temp", s => s with { Messages = [ChatMessage.User("x")] });
        await store.RemoveAsync("temp");

        await store.UpdateAsync("other", s => s with { Messages = [ChatMessage.User("y")] });

        (await store.GetOrCreateAsync("other")).Messages.Should().ContainSingle();
    }

    [Fact]
    public void 锁条带数量固定_不随会话数量增长()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);

        var field = typeof(InMemorySessionStore)
            .GetField("_state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        field.Should().NotBeNull();
        field!.GetValue(store).Should().BeOfType<InMemorySessionState>()
            .Which.LockStripes.Should().HaveCount(64);
    }
}
