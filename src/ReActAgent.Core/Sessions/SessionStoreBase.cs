using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 会话存储的公共基类，负责在写入前按需压缩早期对话。
/// </summary>
public abstract class SessionStoreBase : ISessionStore
{
    /// <summary>
    /// 摘要消息的固定前缀，便于模型与人工识别压缩痕迹。
    /// </summary>
    public const string SummaryPrefix = "[历史摘要]";

    private readonly IMessageSummarizer? _summarizer;
    private readonly int _keepRecentMessages;
    private readonly bool _keepOriginalMessages;
    private readonly ITraceSink? _trace;
    private readonly ILogger<SessionStoreBase> _logger;

    /// <summary>
    /// 使用会话配置与可选的摘要依赖初始化基类。
    /// </summary>
    /// <param name="options">会话配置；提供压缩阈值、保留条数与是否保留原文。</param>
    /// <param name="summarizer">摘要生成器；为 <see langword="null"/> 时不压缩。</param>
    /// <param name="trace">轨迹输出目标；用于记录摘要内容以便复核。</param>
    /// <param name="logger">日志记录器；为 <see langword="null"/> 时丢弃日志。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    protected SessionStoreBase(
        IOptions<SessionOptions> options,
        IMessageSummarizer? summarizer,
        ITraceSink? trace,
        ILogger<SessionStoreBase>? logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        var value = options.Value;

        SummarizeAfterMessages = value.SummarizeAfterMessages;
        _summarizer = summarizer;
        _keepRecentMessages = value.KeepRecentMessages > 0 ? value.KeepRecentMessages : 20;
        _keepOriginalMessages = value.KeepOriginalMessages;
        _trace = trace;
        _logger = logger ?? NullLogger<SessionStoreBase>.Instance;
    }

    /// <summary>
    /// 获取触发压缩的消息条数阈值；小于 1 表示关闭压缩。
    /// </summary>
    protected int SummarizeAfterMessages { get; }

    /// <summary>
    /// 获取该实现对应的存储方式。
    /// </summary>
    public abstract SessionStorageMode Mode { get; }

    /// <summary>
    /// 获取指定会话；会话不存在时创建一个空会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话快照。</returns>
    public abstract Task<AgentSession> GetOrCreateAsync(string sessionId, CancellationToken ct = default);

    /// <summary>
    /// 保存会话快照，覆盖同标识的既有版本。
    /// </summary>
    /// <param name="session">待保存的会话快照。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>表示异步保存操作的任务。</returns>
    public abstract Task SaveAsync(AgentSession session, CancellationToken ct = default);

    /// <summary>
    /// 以原子方式更新指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="updater">基于当前会话产生新会话的更新函数。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>更新后的会话快照。</returns>
    public abstract Task<AgentSession> UpdateAsync(
        string sessionId,
        Func<AgentSession, AgentSession> updater,
        CancellationToken ct = default);

    /// <summary>
    /// 列出当前全部会话标识。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话标识集合。</returns>
    public abstract Task<IReadOnlyList<string>> ListSessionIdsAsync(CancellationToken ct = default);

    /// <summary>
    /// 删除指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话原本存在返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public abstract Task<bool> RemoveAsync(string sessionId, CancellationToken ct = default);

    /// <summary>
    /// 在消息条数超限时压缩早期对话。
    /// </summary>
    /// <param name="session">待压缩的会话快照。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>压缩后的会话；无需压缩时返回原实例。</returns>
    protected async Task<AgentSession> CompressAsync(AgentSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (SummarizeAfterMessages < 1 || _summarizer is null)
        {
            return session;
        }

        var messages = session.Messages;
        var headCount = messages.Count > 0 && messages[0].Role == ChatRole.System ? 1 : 0;

        if (messages.Count - headCount <= SummarizeAfterMessages)
        {
            return session;
        }

        var splitIndex = FindSplitIndex(messages, headCount);

        if (splitIndex <= headCount)
        {
            return session;
        }

        var older = messages.Take(splitIndex).Skip(headCount).ToList();
        var recent = messages.Skip(splitIndex).ToList();

        string? summary = null;

        try
        {
            summary = await _summarizer.SummarizeAsync(older, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "会话 {SessionId} 的历史摘要生成失败，改为直接丢弃最早的对话。", session.SessionId);
        }

        var head = messages.Take(headCount).ToList();
        var compressed = new List<ChatMessage>(head.Count + 1 + recent.Count);
        compressed.AddRange(head);

        if (!string.IsNullOrWhiteSpace(summary))
        {
            compressed.Add(ChatMessage.User($"{SummaryPrefix}\n{summary}"));
            EmitSummaryEvent(session.SessionId, older.Count, summary);
        }

        if (_keepOriginalMessages)
        {
            compressed.AddRange(older);
        }

        compressed.AddRange(recent);

        return session with { Messages = compressed };
    }

    /// <summary>
    /// 向轨迹输出目标发送一条摘要事件。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="compressedCount">被压缩的消息条数。</param>
    /// <param name="summary">摘要正文。</param>
    private void EmitSummaryEvent(string sessionId, int compressedCount, string summary)
    {
        if (_trace is null)
        {
            return;
        }

        try
        {
            _trace.OnEvent(new TraceEvent
            {
                Type = TraceEventType.SessionSummary,
                Timestamp = DateTimeOffset.UtcNow,
                Name = sessionId,
                Summary = SecretRedactor.Redact(summary),
                IsError = false,
            });

            _logger.LogDebug(
                "会话 {SessionId} 的 {Count} 条历史被压缩为摘要。",
                sessionId,
                compressedCount);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "写入摘要轨迹失败，会话 {SessionId}", sessionId);
        }
    }

    /// <summary>
    /// 找出压缩的分界点。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <param name="headCount">系统提示词占据的头部条数。</param>
    /// <returns>分界下标；找不到合法分界时返回 <paramref name="headCount"/>。</returns>
    private int FindSplitIndex(IReadOnlyList<ChatMessage> messages, int headCount)
    {
        var candidate = messages.Count - _keepRecentMessages;

        if (candidate <= headCount)
        {
            return headCount;
        }

        var roundStart = ContextTrimmer.NextRoundStart(messages, candidate);

        return roundStart < messages.Count ? roundStart : headCount;
    }
}
