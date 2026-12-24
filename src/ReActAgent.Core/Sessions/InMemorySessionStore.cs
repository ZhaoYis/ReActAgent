using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 基于内存字典的会话存储实现。
/// </summary>
public sealed class InMemorySessionStore : SessionStoreBase
{
    private readonly InMemorySessionState _state;
    private readonly int _maxSessions;
    private readonly int _maxMessagesPerSession;
    private readonly TimeSpan _timeToLive;

    /// <summary>
    /// 使用会话配置中的容量参数初始化存储。
    /// </summary>
    /// <param name="options">会话配置；提供会话数量上限、单会话消息上限、存活时长与压缩阈值。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public InMemorySessionStore(IOptions<SessionOptions> options)
        : this(options, new InMemorySessionState(), summarizer: null, trace: null, logger: null)
    {
    }

    /// <summary>
    /// 使用共享会话状态初始化存储。
    /// </summary>
    /// <param name="options">会话配置；提供会话数量上限、单会话消息上限、存活时长与压缩阈值。</param>
    /// <param name="state">跨请求共享的会话表与锁条带。</param>
    /// <param name="summarizer">摘要生成器；未提供或压缩阈值小于 1 时不压缩。</param>
    /// <param name="trace">轨迹输出目标；用于记录摘要内容。</param>
    /// <param name="logger">日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 或 <paramref name="state"/> 为 <see langword="null"/> 时抛出。</exception>
    internal InMemorySessionStore(
        IOptions<SessionOptions> options,
        InMemorySessionState state,
        IMessageSummarizer? summarizer,
        ITraceSink? trace,
        ILogger<InMemorySessionStore>? logger)
        : base(options, summarizer, trace, logger)
    {
        ArgumentNullException.ThrowIfNull(state);

        var value = options.Value;

        _state = state;
        _maxSessions = Math.Max(1, value.MaxSessions);
        _maxMessagesPerSession = Math.Max(1, value.MaxMessagesPerSession);
        _timeToLive = value.TimeToLive;
    }

    /// <summary>
    /// 获取该实现对应的存储方式。
    /// </summary>
    public override SessionStorageMode Mode => SessionStorageMode.Memory;

    /// <summary>
    /// 获取指定会话；会话不存在时创建一个空会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话快照。</returns>
    public override Task<AgentSession> GetOrCreateAsync(string sessionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        ct.ThrowIfCancellationRequested();

        var gate = GetGate(sessionId);

        lock (gate)
        {
            var existing = _state.Sessions.GetValueOrDefault(sessionId);
            if (existing is not null && !IsExpired(existing))
            {
                return Task.FromResult(existing);
            }

            var now = DateTimeOffset.UtcNow;
            var created = new AgentSession
            {
                SessionId = sessionId,
                CreatedAt = now,
                UpdatedAt = now,
            };

            _state.Sessions[sessionId] = created;
            EnforceCapacity();

            return Task.FromResult(created);
        }
    }

    /// <summary>
    /// 保存会话快照，覆盖同标识的既有版本。
    /// </summary>
    /// <param name="session">待保存的会话快照。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>表示异步保存操作的任务。</returns>
    public override async Task SaveAsync(AgentSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        ct.ThrowIfCancellationRequested();

        var compressed = await CompressAsync(session, ct).ConfigureAwait(false);
        Persist(compressed);
    }

    /// <summary>
    /// 以原子方式更新指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="updater">基于当前会话产生新会话的更新函数。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>更新后的会话快照。</returns>
    public override async Task<AgentSession> UpdateAsync(
        string sessionId,
        Func<AgentSession, AgentSession> updater,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(updater);

        ct.ThrowIfCancellationRequested();

        var updated = UpdateCore(sessionId, updater);

        if (SummarizeAfterMessages < 1)
        {
            return updated;
        }

        var compressed = await CompressAsync(updated, ct).ConfigureAwait(false);

        if (ReferenceEquals(compressed, updated))
        {
            return updated;
        }

        return ReplaceIfUnchanged(sessionId, updated.UpdatedAt, compressed);
    }

    /// <summary>
    /// 列出当前全部会话标识。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话标识集合。</returns>
    public override Task<IReadOnlyList<string>> ListSessionIdsAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<string>>(_state.Sessions.Keys.ToArray());
    }

    /// <summary>
    /// 删除指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话原本存在返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public override Task<bool> RemoveAsync(string sessionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        ct.ThrowIfCancellationRequested();
        return Task.FromResult(_state.Sessions.TryRemove(sessionId, out _));
    }

    /// <summary>
    /// 在锁内执行一次更新并写回。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="updater">更新函数；只调用一次。</param>
    /// <returns>写回后的会话快照。</returns>
    private AgentSession UpdateCore(string sessionId, Func<AgentSession, AgentSession> updater)
    {
        var gate = GetGate(sessionId);

        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            var current = _state.Sessions.GetValueOrDefault(sessionId);

            if (current is null || IsExpired(current))
            {
                current = new AgentSession
                {
                    SessionId = sessionId,
                    CreatedAt = now,
                    UpdatedAt = now,
                };
            }

            var proposed = updater(current);
            var updated = proposed with
            {
                Messages = TrimMessages(proposed.Messages),
                UpdatedAt = now,
            };

            _state.Sessions[sessionId] = updated;
            EnforceCapacity();

            return updated;
        }
    }

    /// <summary>
    /// 在会话版本未变化时写回压缩结果。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="expectedUpdatedAt">压缩开始时的会话版本。</param>
    /// <param name="compressed">压缩后的会话。</param>
    /// <returns>写回后的会话；版本已变化时返回当前会话。</returns>
    private AgentSession ReplaceIfUnchanged(
        string sessionId,
        DateTimeOffset expectedUpdatedAt,
        AgentSession compressed)
    {
        var gate = GetGate(sessionId);

        lock (gate)
        {
            var current = _state.Sessions.GetValueOrDefault(sessionId);

            if (current is null || current.UpdatedAt != expectedUpdatedAt)
            {
                return current ?? compressed;
            }

            var replaced = compressed with
            {
                Messages = TrimMessages(compressed.Messages),
                UpdatedAt = DateTimeOffset.UtcNow,
            };

            _state.Sessions[sessionId] = replaced;
            return replaced;
        }
    }

    /// <summary>
    /// 裁剪并写入会话快照。
    /// </summary>
    /// <param name="session">待写入的会话。</param>
    private void Persist(AgentSession session)
    {
        var trimmed = session with
        {
            Messages = TrimMessages(session.Messages),
            UpdatedAt = DateTimeOffset.UtcNow,
        };

        _state.Sessions[session.SessionId] = trimmed;
        EnforceCapacity();
    }

    /// <summary>
    /// 取得某会话对应的锁。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <returns>该会话的锁对象。</returns>
    private object GetGate(string sessionId) =>
        _state.LockStripes[(uint)sessionId.GetHashCode(StringComparison.Ordinal) % _state.LockStripes.Length];

    private bool IsExpired(AgentSession session) =>
        _timeToLive > TimeSpan.Zero && DateTimeOffset.UtcNow - session.UpdatedAt > _timeToLive;

    private IReadOnlyList<ChatMessage> TrimMessages(IReadOnlyList<ChatMessage> messages) =>
        ContextTrimmer.TrimToCount(messages, _maxMessagesPerSession);

    /// <summary>
    /// 在会话数超限时淘汰最久未更新的会话。
    /// </summary>
    private void EnforceCapacity()
    {
        var excess = _state.Sessions.Count - _maxSessions;
        if (excess <= 0)
        {
            return;
        }

        var victims = excess == 1
            ? FindOldestSessionKey() is { } oldest ? [oldest] : []
            : _state.Sessions
                .OrderBy(kvp => kvp.Value.UpdatedAt)
                .Take(excess)
                .Select(kvp => kvp.Key)
                .ToArray();

        foreach (var key in victims)
        {
            _state.Sessions.TryRemove(key, out _);
        }
    }

    /// <summary>
    /// 找出最久未更新的会话标识。
    /// </summary>
    /// <returns>最久未更新的会话标识；没有会话时返回 <see langword="null"/>。</returns>
    private string? FindOldestSessionKey()
    {
        string? oldestKey = null;
        var oldestAt = DateTimeOffset.MaxValue;

        foreach (var kvp in _state.Sessions)
        {
            if (kvp.Value.UpdatedAt <= oldestAt)
            {
                oldestAt = kvp.Value.UpdatedAt;
                oldestKey = kvp.Key;
            }
        }

        return oldestKey;
    }
}
