namespace ReActAgent.Tests.Core;

using ReActAgent.Core.Sessions;

/// <summary>
/// 验证默认会话存储按压缩阈值压缩早期对话。
/// </summary>
public sealed class SessionStoreCompressionTests
{
    [Fact]
    public async Task SaveAsync_消息数超阈值_早期对话被摘要替换()
    {
        var store = CreateMemoryStore(new StubSummarizer("摘要内容"), summarizeAfter: 4, keepRecent: 2);

        var session = CreateSession(
            ChatMessage.System("系统"),
            ChatMessage.User("第一轮"),
            ChatMessage.Assistant("回答一"),
            ChatMessage.User("第二轮"),
            ChatMessage.Assistant("回答二"),
            ChatMessage.User("第三轮"),
            ChatMessage.Assistant("回答三"));

        await store.SaveAsync(session);

        var loaded = await store.GetOrCreateAsync("s");

        loaded.Messages[0].Role.Should().Be(ChatRole.System);
        loaded.Messages[1].Content.Should().Contain(SessionStoreBase.SummaryPrefix).And.Contain("摘要内容");
        loaded.Messages.Should().HaveCountLessThan(session.Messages.Count);
    }

    [Fact]
    public async Task SaveAsync_消息数未超阈值_保持原样()
    {
        var store = CreateMemoryStore(new StubSummarizer("摘要内容"), summarizeAfter: 10, keepRecent: 2);

        await store.SaveAsync(CreateSession(ChatMessage.System("系统"), ChatMessage.User("只有一条")));

        var loaded = await store.GetOrCreateAsync("s");
        loaded.Messages.Should().HaveCount(2);
    }

    [Fact]
    public async Task SaveAsync_阈值为零_即使提供摘要器也不压缩()
    {
        var store = CreateMemoryStore(new StubSummarizer("摘要内容"), summarizeAfter: 0, keepRecent: 2);

        await store.SaveAsync(CreateSession(
            ChatMessage.System("系统"),
            ChatMessage.User("第一轮"),
            ChatMessage.Assistant("回答一"),
            ChatMessage.User("第二轮")));

        var loaded = await store.GetOrCreateAsync("s");
        loaded.Messages.Should().HaveCount(4);
        loaded.Messages.Should().NotContain(message => message.Content.Contains(SessionStoreBase.SummaryPrefix));
    }

    [Fact]
    public async Task SaveAsync_摘要失败_降级为丢弃最早对话且不抛异常()
    {
        var store = CreateMemoryStore(new FailingSummarizer(), summarizeAfter: 3, keepRecent: 2);

        var act = async () => await store.SaveAsync(CreateSession(
            ChatMessage.System("系统"),
            ChatMessage.User("第一轮"),
            ChatMessage.Assistant("回答一"),
            ChatMessage.User("第二轮"),
            ChatMessage.Assistant("回答二")));

        await act.Should().NotThrowAsync();

        var loaded = await store.GetOrCreateAsync("s");
        loaded.Messages.Should().NotContain(message => message.Content == "第一轮");
        loaded.Messages.Should().Contain(message => message.Content == "第二轮");
    }

    [Fact]
    public async Task SaveAsync_压缩后保留部分以用户消息开头_不产生孤儿工具结果()
    {
        var store = CreateMemoryStore(new StubSummarizer("摘要内容"), summarizeAfter: 6, keepRecent: 2);

        await store.SaveAsync(CreateSession(
            ChatMessage.System("系统"),
            ChatMessage.User("第一轮"),
            ChatMessage.Assistant("调用", [new ToolCall { Id = "c1", FunctionName = "calc", ArgumentsJson = "{}" }]),
            ChatMessage.Tool("c1", "结果"),
            ChatMessage.Assistant("回答一"),
            ChatMessage.User("第二轮"),
            ChatMessage.Assistant("调用2", [new ToolCall { Id = "c2", FunctionName = "calc", ArgumentsJson = "{}" }]),
            ChatMessage.Tool("c2", "结果2")));

        var loaded = await store.GetOrCreateAsync("s");

        var answered = loaded.Messages
            .Where(message => message.Role == ChatRole.Tool)
            .Select(message => message.ToolCallId)
            .ToHashSet();

        foreach (var message in loaded.Messages.Where(message => message.Role == ChatRole.Assistant))
        {
            foreach (var call in message.ToolCalls)
            {
                answered.Should().Contain(call.Id);
            }
        }
    }

    [Fact]
    public async Task UpdateAsync_消息数超阈值_写回压缩后的会话()
    {
        var store = CreateMemoryStore(new StubSummarizer("摘要内容"), summarizeAfter: 3, keepRecent: 2);

        var updated = await store.UpdateAsync("s", _ => CreateSession(
            ChatMessage.System("系统"),
            ChatMessage.User("第一轮"),
            ChatMessage.Assistant("回答一"),
            ChatMessage.User("第二轮"),
            ChatMessage.Assistant("回答二")));

        updated.Messages.Should().Contain(message => message.Content.Contains("摘要内容"));

        var loaded = await store.GetOrCreateAsync("s");
        loaded.Messages.Should().Contain(message => message.Content.Contains(SessionStoreBase.SummaryPrefix));
    }

    [Fact]
    public async Task SaveAsync_文件存储开启压缩_重新读取得到摘要()
    {
        using var sandbox = new TempSandbox();
        var options = Options.Create(new SessionOptions
        {
            StoragePath = sandbox.Root,
            SummarizeAfterMessages = 3,
            KeepRecentMessages = 2,
        });
        var store = new FileSystemSessionStore(
            options,
            new FileSystemSessionLockState(),
            new StubSummarizer("摘要内容"),
            trace: null,
            logger: null);

        await store.SaveAsync(CreateSession(
            ChatMessage.System("系统"),
            ChatMessage.User("第一轮"),
            ChatMessage.Assistant("回答一"),
            ChatMessage.User("第二轮"),
            ChatMessage.Assistant("回答二")));

        var loaded = await store.GetOrCreateAsync("s");
        loaded.Messages.Should().Contain(message => message.Content.Contains("摘要内容"));
    }

    /// <summary>
    /// 构造带摘要能力的内存会话存储。
    /// </summary>
    /// <param name="summarizer">摘要生成器。</param>
    /// <param name="summarizeAfter">触发压缩的消息条数阈值。</param>
    /// <param name="keepRecent">压缩时保留的最近消息条数。</param>
    /// <returns>内存会话存储。</returns>
    private static InMemorySessionStore CreateMemoryStore(
        IMessageSummarizer summarizer,
        int summarizeAfter,
        int keepRecent) =>
        new(
            Options.Create(new SessionOptions
            {
                SummarizeAfterMessages = summarizeAfter,
                KeepRecentMessages = keepRecent,
            }),
            new InMemorySessionState(),
            summarizer,
            trace: null,
            logger: null);

    /// <summary>
    /// 构造标识为 s 的会话快照。
    /// </summary>
    /// <param name="messages">会话消息。</param>
    /// <returns>会话快照。</returns>
    private static AgentSession CreateSession(params ChatMessage[] messages) => new()
    {
        SessionId = "s",
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow,
        Messages = messages,
    };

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
