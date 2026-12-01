using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 在会话写入时把早期对话压缩为摘要的存储装饰器。
/// </summary>
/// <remarks>
/// <para><b>职责：</b>包装另一个 <see cref="ISessionStore"/>，
/// 在会话消息条数超过阈值时，把最早的一段对话交给
/// <see cref="IMessageSummarizer"/> 压缩成一条摘要消息后再落盘。</para>
/// <para><b>为什么在存储层做：</b>压缩后的会话本身就是"短历史"，
/// 后续续接天然受益；而在请求层压缩则每次都要重新压缩一遍。</para>
/// <para><b>边界安全：</b>压缩点必须落在回合边界上，
/// 否则被保留的后半段会出现"tool 消息找不到对应调用请求"的非法序列。</para>
/// <para><b>失败降级：</b>摘要失败时退化为"直接丢弃最早的完整回合"，
/// 会话继续可用，只损失细节，不抛异常中断流程。</para>
/// <para><b>线程安全：</b>本类无可变状态，委托给内层存储的并发语义。</para>
/// </remarks>
public sealed class SummarizingSessionStore : ISessionStore
{
    /// <summary>
    /// 摘要消息的固定前缀，便于模型与人工识别压缩痕迹。
    /// </summary>
    public const string SummaryPrefix = "[历史摘要]";

    private readonly ISessionStore _inner;
    private readonly IMessageSummarizer _summarizer;
    private readonly int _summarizeAfterMessages;
    private readonly int _keepRecentMessages;
    private readonly ILogger<SummarizingSessionStore> _logger;

    /// <summary>
    /// 使用给定的参数初始化装饰器。
    /// </summary>
    /// <param name="inner">被装饰的存储实现。</param>
    /// <param name="summarizer">摘要生成器。</param>
    /// <param name="summarizeAfterMessages">消息条数超过该阈值时触发压缩；小于 1 表示不压缩。</param>
    /// <param name="keepRecentMessages">压缩时保留的最近消息条数下限。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> 或 <paramref name="summarizer"/> 为 <see langword="null"/> 时抛出。</exception>
    public SummarizingSessionStore(
        ISessionStore inner,
        IMessageSummarizer summarizer,
        int summarizeAfterMessages,
        int keepRecentMessages,
        ILogger<SummarizingSessionStore>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(summarizer);

        _inner = inner;
        _summarizer = summarizer;
        _summarizeAfterMessages = summarizeAfterMessages;
        _keepRecentMessages = keepRecentMessages > 0 ? keepRecentMessages : 20;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<SummarizingSessionStore>.Instance;
    }

    /// <summary>
    /// 获取指定会话；会话不存在时创建一个空会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话快照。</returns>
    public Task<AgentSession> GetOrCreateAsync(string sessionId, CancellationToken ct = default) =>
        _inner.GetOrCreateAsync(sessionId, ct);

    /// <summary>
    /// 保存会话快照；写入前先按需压缩早期对话。
    /// </summary>
    /// <param name="session">待保存的会话快照。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>表示异步保存操作的任务。</returns>
    public async Task SaveAsync(AgentSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var compressed = await CompressAsync(session, ct).ConfigureAwait(false);

        await _inner.SaveAsync(compressed, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 以原子方式更新指定会话；写入前先按需压缩早期对话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="updater">基于当前会话产生新会话的更新函数。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>更新后的会话快照。</returns>
    public async Task<AgentSession> UpdateAsync(
        string sessionId,
        Func<AgentSession, AgentSession> updater,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(updater);

        var updated = await _inner.UpdateAsync(
            sessionId,
            session => updater(session),
            ct).ConfigureAwait(false);

        var compressed = await CompressAsync(updated, ct).ConfigureAwait(false);

        if (ReferenceEquals(compressed, updated))
        {
            return updated;
        }

        // 压缩会整体替换消息列表，因此必须确认会话在压缩期间没有被其它任务改过：
        // 版本（UpdatedAt）不一致时放弃本次压缩，宁可让会话多留一段历史，
        // 也不能把并发写入的消息整段覆盖掉。
        return await _inner.UpdateAsync(
            sessionId,
            current => current.UpdatedAt == updated.UpdatedAt ? compressed : current,
            ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 列出当前全部会话标识。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话标识集合。</returns>
    public Task<IReadOnlyList<string>> ListSessionIdsAsync(CancellationToken ct = default) =>
        _inner.ListSessionIdsAsync(ct);

    /// <summary>
    /// 删除指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话原本存在返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public Task<bool> RemoveAsync(string sessionId, CancellationToken ct = default) =>
        _inner.RemoveAsync(sessionId, ct);

    /// <summary>
    /// 在消息条数超限时压缩早期对话。
    /// </summary>
    /// <param name="session">待压缩的会话快照。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>压缩后的会话；无需压缩时返回原实例。</returns>
    private async Task<AgentSession> CompressAsync(AgentSession session, CancellationToken ct)
    {
        if (_summarizeAfterMessages < 1)
        {
            return session;
        }

        var messages = session.Messages;
        var headCount = messages.Count > 0 && messages[0].Role == ChatRole.System ? 1 : 0;

        if (messages.Count - headCount <= _summarizeAfterMessages)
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
            // 摘要失败不中断会话：退化为丢弃最早的完整回合。
            _logger.LogWarning(ex, "会话 {SessionId} 的历史摘要生成失败，改为直接丢弃最早的对话。", session.SessionId);
        }

        var head = messages.Take(headCount).ToList();
        var compressed = new List<ChatMessage>(head.Count + 1 + recent.Count);
        compressed.AddRange(head);

        if (!string.IsNullOrWhiteSpace(summary))
        {
            compressed.Add(ChatMessage.User($"{SummaryPrefix}\n{summary}"));
        }

        compressed.AddRange(recent);

        return session with { Messages = compressed };
    }

    /// <summary>
    /// 找出压缩的分界点。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <param name="headCount">系统提示词占据的头部条数。</param>
    /// <returns>分界下标；找不到合法分界时返回 <paramref name="headCount"/>。</returns>
    /// <remarks>
    /// 分界必须落在回合起点（一条 user 消息）上：
    /// 否则保留下来的后半段会以 tool 消息或 assistant 工具调用开头，
    /// 序列在协议层面是非法的。
    /// </remarks>
    private int FindSplitIndex(IReadOnlyList<ChatMessage> messages, int headCount)
    {
        var candidate = messages.Count - _keepRecentMessages;

        if (candidate <= headCount)
        {
            return headCount;
        }

        for (var i = candidate; i < messages.Count; i++)
        {
            if (messages[i].Role == ChatRole.User)
            {
                return i;
            }
        }

        return headCount;
    }
}
