using ReActAgent.Core.Sessions;

namespace ReActAgent.Tests.Core;

public sealed class SessionTests
{
    [Fact]
    public async Task GetOrCreateAsync_首次调用_返回空会话()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);

        var session = await store.GetOrCreateAsync("s1");

        session.SessionId.Should().Be("s1");
        session.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_多次更新_消息累加而不是覆盖()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);

        await store.UpdateAsync("s1", s => s with { Messages = [.. s.Messages, ChatMessage.User("一")] });
        var updated = await store.UpdateAsync("s1", s => s with { Messages = [.. s.Messages, ChatMessage.User("二")] });

        updated.Messages.Should().HaveCount(2);
        updated.Messages[0].Content.Should().Be("一");
        updated.Messages[1].Content.Should().Be("二");
    }

    [Fact]
    public async Task UpdateAsync_并发更新_不丢失消息()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(i =>
            store.UpdateAsync("s1", s => s with { Messages = [.. s.Messages, ChatMessage.User($"m{i}")] })));

        var session = await store.GetOrCreateAsync("s1");
        session.Messages.Should().HaveCount(20);
    }

    [Fact]
    public async Task GetOrCreateAsync_同一会话正在更新_等待更新完成而不是返回空会话()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);

        var updateEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseUpdate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // 更新在会话锁内挂起：这段时间里"创建会话"必须等它结束，
        // 否则并发续接会拿到一份空快照，本轮的历史就丢了。
        var updateTask = Task.Run(() => store.UpdateAsync("s1", session =>
        {
            updateEntered.SetResult();
            releaseUpdate.Task.GetAwaiter().GetResult();

            return session with { Messages = [.. session.Messages, ChatMessage.User("更新写入")] };
        }));

        await updateEntered.Task;

        var createTask = Task.Run(() => store.GetOrCreateAsync("s1"));

        var completed = await Task.WhenAny(createTask, Task.Delay(300));

        releaseUpdate.SetResult();
        await updateTask;

        completed.Should().NotBe(createTask, "创建会话必须与同一会话的更新互斥");

        var created = await createTask;
        created.Messages.Should().Contain(m => m.Content == "更新写入");
    }

    [Fact]
    public async Task SaveAsync_超出单会话上限_只保留最近的消息()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions
        {
            MaxSessions = 10,
            MaxMessagesPerSession = 3,
            TimeToLive = TimeSpan.Zero,
        }), null, null, null);

        var messages = Enumerable.Range(0, 10).Select(i => ChatMessage.User($"m{i}")).ToList();
        await store.SaveAsync(new AgentSession { SessionId = "s1", Messages = messages });

        var session = await store.GetOrCreateAsync("s1");

        session.Messages.Should().HaveCount(3);
        session.Messages[^1].Content.Should().Be("m9");
    }

    [Fact]
    public async Task RemoveAsync_删除已存在会话_返回true()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        await store.GetOrCreateAsync("s1");

        (await store.RemoveAsync("s1")).Should().BeTrue();
        (await store.ListSessionIdsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task 超出会话数量上限_淘汰最久未更新的会话()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions
        {
            MaxSessions = 3,
            MaxMessagesPerSession = 10,
            TimeToLive = TimeSpan.Zero,
        }), null, null, null);

        await store.UpdateAsync("s1", s => s with { Messages = [ChatMessage.User("a")] });
        await Task.Delay(10);
        await store.UpdateAsync("s2", s => s with { Messages = [ChatMessage.User("b")] });
        await Task.Delay(10);
        await store.UpdateAsync("s3", s => s with { Messages = [ChatMessage.User("c")] });
        await Task.Delay(10);

        // 再写一个就超限：最旧的 s1 应被淘汰。
        await store.UpdateAsync("s4", s => s with { Messages = [ChatMessage.User("d")] });

        var ids = await store.ListSessionIdsAsync();

        ids.Should().HaveCount(3);
        ids.Should().NotContain("s1");
        ids.Should().Contain(["s2", "s3", "s4"]);
    }

    [Fact]
    public async Task 超出会话数量上限_一次性淘汰多个最旧会话()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions
        {
            MaxSessions = 2,
            MaxMessagesPerSession = 10,
            TimeToLive = TimeSpan.Zero,
        }), null, null, null);

        await store.UpdateAsync("s1", s => s with { Messages = [ChatMessage.User("a")] });
        await Task.Delay(10);
        await store.UpdateAsync("s2", s => s with { Messages = [ChatMessage.User("b")] });
        await Task.Delay(10);
        await store.UpdateAsync("s3", s => s with { Messages = [ChatMessage.User("c")] });
        await Task.Delay(10);
        await store.UpdateAsync("s4", s => s with { Messages = [ChatMessage.User("d")] });

        var ids = await store.ListSessionIdsAsync();

        ids.Should().HaveCount(2);
        ids.Should().NotContain("s1");
        ids.Should().NotContain("s2");
    }
}
