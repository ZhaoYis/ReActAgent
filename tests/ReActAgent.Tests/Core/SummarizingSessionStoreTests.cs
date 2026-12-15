namespace ReActAgent.Tests.Core;

using ReActAgent.Core.Sessions;

/// <summary>
/// 验证滚动摘要会话存储的行为。
/// </summary>
public sealed class SummarizingSessionStoreTests
{
    [Fact]
    public async Task SaveAsync_消息数超阈值_早期对话被摘要替换()
    {
        var inner = new InMemorySessionStore(Options.Create(new SessionOptions()));
        var store = new SummarizingSessionStore(inner, new StubSummarizer("摘要内容"), Options.Create(new SessionOptions { SummarizeAfterMessages = 4, KeepRecentMessages = 2 }));

        var session = new AgentSession
        {
            SessionId = "s",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages =
            [
                ChatMessage.System("系统"),
                ChatMessage.User("第一轮"),
                ChatMessage.Assistant("回答一"),
                ChatMessage.User("第二轮"),
                ChatMessage.Assistant("回答二"),
                ChatMessage.User("第三轮"),
                ChatMessage.Assistant("回答三"),
            ],
        };

        await store.SaveAsync(session);

        var loaded = await inner.GetOrCreateAsync("s");

        loaded.Messages[0].Role.Should().Be(ChatRole.System);
        loaded.Messages[1].Content.Should().Contain(SummarizingSessionStore.SummaryPrefix).And.Contain("摘要内容");
        loaded.Messages.Should().HaveCountLessThan(session.Messages.Count);
    }

    [Fact]
    public async Task SaveAsync_消息数未超阈值_保持原样()
    {
        var inner = new InMemorySessionStore(Options.Create(new SessionOptions()));
        var store = new SummarizingSessionStore(inner, new StubSummarizer("摘要内容"), Options.Create(new SessionOptions { SummarizeAfterMessages = 10, KeepRecentMessages = 2 }));

        var session = new AgentSession
        {
            SessionId = "s",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages = [ChatMessage.System("系统"), ChatMessage.User("只有一条")],
        };

        await store.SaveAsync(session);

        var loaded = await inner.GetOrCreateAsync("s");
        loaded.Messages.Should().HaveCount(2);
    }

    [Fact]
    public async Task SaveAsync_摘要失败_降级为丢弃最早对话且不抛异常()
    {
        var inner = new InMemorySessionStore(Options.Create(new SessionOptions()));
        var store = new SummarizingSessionStore(inner, new FailingSummarizer(), Options.Create(new SessionOptions { SummarizeAfterMessages = 3, KeepRecentMessages = 2 }));

        var session = new AgentSession
        {
            SessionId = "s",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages =
            [
                ChatMessage.System("系统"),
                ChatMessage.User("第一轮"),
                ChatMessage.Assistant("回答一"),
                ChatMessage.User("第二轮"),
                ChatMessage.Assistant("回答二"),
            ],
        };

        var act = async () => await store.SaveAsync(session);

        await act.Should().NotThrowAsync();

        var loaded = await inner.GetOrCreateAsync("s");
        loaded.Messages.Should().NotContain(m => m.Content == "第一轮");
        loaded.Messages.Should().Contain(m => m.Content == "第二轮");
    }

    [Fact]
    public async Task SaveAsync_压缩后保留部分以用户消息开头_不产生孤儿工具结果()
    {
        var inner = new InMemorySessionStore(Options.Create(new SessionOptions()));
        var store = new SummarizingSessionStore(inner, new StubSummarizer("摘要内容"), Options.Create(new SessionOptions { SummarizeAfterMessages = 6, KeepRecentMessages = 2 }));

        var session = new AgentSession
        {
            SessionId = "s",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages =
            [
                ChatMessage.System("系统"),
                ChatMessage.User("第一轮"),
                ChatMessage.Assistant("调用", [new ToolCall { Id = "c1", FunctionName = "calc", ArgumentsJson = "{}" }]),
                ChatMessage.Tool("c1", "结果"),
                ChatMessage.Assistant("回答一"),
                ChatMessage.User("第二轮"),
                ChatMessage.Assistant("调用2", [new ToolCall { Id = "c2", FunctionName = "calc", ArgumentsJson = "{}" }]),
                ChatMessage.Tool("c2", "结果2"),
            ],
        };

        await store.SaveAsync(session);

        var loaded = await inner.GetOrCreateAsync("s");

        var answered = loaded.Messages
            .Where(m => m.Role == ChatRole.Tool)
            .Select(m => m.ToolCallId)
            .ToHashSet();

        foreach (var message in loaded.Messages.Where(m => m.Role == ChatRole.Assistant))
        {
            foreach (var call in message.ToolCalls)
            {
                answered.Should().Contain(call.Id);
            }
        }
    }

    [Fact]
    public async Task GetOrCreateAsync_委托给内层存储()
    {
        var inner = new InMemorySessionStore(Options.Create(new SessionOptions()));
        var store = new SummarizingSessionStore(inner, new StubSummarizer("摘要内容"), Options.Create(new SessionOptions { SummarizeAfterMessages = 4, KeepRecentMessages = 2 }));

        var session = await store.GetOrCreateAsync("s");

        session.SessionId.Should().Be("s");
        (await store.ListSessionIdsAsync()).Should().Contain("s");
        (await store.RemoveAsync("s")).Should().BeTrue();
    }

    private sealed class StubSummarizer : IMessageSummarizer
    {
        private readonly string _summary;

        public StubSummarizer(string summary)
        {
            _summary = summary;
        }

        public Task<string> SummarizeAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default) =>
            Task.FromResult(_summary);
    }

    private sealed class FailingSummarizer : IMessageSummarizer
    {
        public Task<string> SummarizeAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default) =>
            throw new InvalidOperationException("摘要服务不可用");
    }
}
