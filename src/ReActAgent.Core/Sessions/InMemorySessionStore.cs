using System.Collections.Concurrent;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 基于内存字典的会话存储实现。
/// </summary>
/// <remarks>
/// <para><b>线程安全：</b>本实现是线程安全的。同一会话的读改写通过会话级锁串行化，
/// 不会因为并发续接而丢失消息。</para>
/// <para><b>生命周期：</b>会话存活于进程内存中，进程退出即丢失。
/// 需要持久化时应实现 <see cref="ISessionStore"/> 的其他版本。</para>
/// <para><b>容量控制：</b>会话数量与单会话消息数均有上限，超限时按最早消息优先淘汰，
/// 防止长时间运行的进程内存无限增长。消息裁剪以完整回合为单位，
/// 不会切出"工具结果找不到对应调用请求"的非法序列。</para>
/// </remarks>
public sealed class InMemorySessionStore : ISessionStore
{
    /// <summary>
    /// 锁条带的数量。
    /// </summary>
    /// <remarks>
    /// 会话标识按哈希落到固定数量的锁上：锁的内存占用因此是常量，
    /// 不会随"历史上出现过的会话标识总数"增长。
    /// </remarks>
    private const int LockStripeCount = 64;

    private readonly ConcurrentDictionary<string, AgentSession> _sessions = new(StringComparer.Ordinal);
    private readonly object[] _lockStripes = CreateLockStripes();
    private readonly int _maxSessions;
    private readonly int _maxMessagesPerSession;
    private readonly TimeSpan _timeToLive;

    /// <summary>
    /// 使用默认容量参数初始化存储。
    /// </summary>
    public InMemorySessionStore()
        : this(maxSessions: 1000, maxMessagesPerSession: 500, timeToLive: TimeSpan.FromHours(24))
    {
    }

    /// <summary>
    /// 使用给定的容量参数初始化存储。
    /// </summary>
    /// <param name="maxSessions">最大会话数量；小于 1 视为 1。</param>
    /// <param name="maxMessagesPerSession">单会话最大消息数；小于 1 视为 1。</param>
    /// <param name="timeToLive">会话过期时长；小于等于零表示永不过期。</param>
    public InMemorySessionStore(int maxSessions, int maxMessagesPerSession, TimeSpan timeToLive)
    {
        _maxSessions = Math.Max(1, maxSessions);
        _maxMessagesPerSession = Math.Max(1, maxMessagesPerSession);
        _timeToLive = timeToLive;
    }

    /// <summary>
    /// 获取指定会话；会话不存在时创建一个空会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话快照。</returns>
    public Task<AgentSession> GetOrCreateAsync(string sessionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        ct.ThrowIfCancellationRequested();

        // 创建路径必须持锁：不持锁时本线程写入的空会话可能落在另一线程的更新写入之后，
        // 把刚写入的消息覆盖掉，并发续接就会拿到一份空快照。
        var gate = GetGate(sessionId);

        lock (gate)
        {
            var existing = _sessions.GetValueOrDefault(sessionId);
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

            _sessions[sessionId] = created;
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
    public Task SaveAsync(AgentSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        ct.ThrowIfCancellationRequested();

        var trimmed = session with
        {
            Messages = TrimMessages(session.Messages),
            UpdatedAt = DateTimeOffset.UtcNow,
        };

        _sessions[session.SessionId] = trimmed;
        EnforceCapacity();

        return Task.CompletedTask;
    }

    /// <summary>
    /// 以原子方式更新指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="updater">基于当前会话产生新会话的更新函数。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>更新后的会话快照。</returns>
    /// <remarks>
    /// 同一会话的更新在会话级锁内串行执行，避免并发续接时相互覆盖。
    /// </remarks>
    public Task<AgentSession> UpdateAsync(
        string sessionId,
        Func<AgentSession, AgentSession> updater,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(updater);

        ct.ThrowIfCancellationRequested();

        var gate = GetGate(sessionId);

        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            var current = _sessions.GetValueOrDefault(sessionId);

            if (current is null || IsExpired(current))
            {
                current = new AgentSession
                {
                    SessionId = sessionId,
                    CreatedAt = now,
                    UpdatedAt = now,
                };
            }

            // updater 只允许被调用一次：它可能包含有副作用的逻辑。
            var proposed = updater(current);
            var updated = proposed with
            {
                Messages = TrimMessages(proposed.Messages),
                UpdatedAt = now,
            };

            _sessions[sessionId] = updated;
            EnforceCapacity();

            return Task.FromResult(updated);
        }
    }

    /// <summary>
    /// 列出当前全部会话标识。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话标识集合。</returns>
    public Task<IReadOnlyList<string>> ListSessionIdsAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<string>>(_sessions.Keys.ToArray());
    }

    /// <summary>
    /// 删除指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话原本存在返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public Task<bool> RemoveAsync(string sessionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        ct.ThrowIfCancellationRequested();
        return Task.FromResult(_sessions.TryRemove(sessionId, out _));
    }

    /// <summary>
    /// 创建锁条带数组。
    /// </summary>
    /// <returns>每条带一个独立锁对象的数组。</returns>
    private static object[] CreateLockStripes()
    {
        var stripes = new object[LockStripeCount];

        for (var i = 0; i < stripes.Length; i++)
        {
            stripes[i] = new object();
        }

        return stripes;
    }

    /// <summary>
    /// 取得某会话对应的锁。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <returns>该会话的锁对象。</returns>
    /// <remarks>
    /// 同一会话恒定映射到同一条带，因此同一会话的更新仍然互斥；
    /// 不同会话可能共用一条带而相互等待，这只会带来轻微争用，不影响正确性。
    /// </remarks>
    private object GetGate(string sessionId) =>
        _lockStripes[(uint)sessionId.GetHashCode(StringComparison.Ordinal) % LockStripeCount];

    private bool IsExpired(AgentSession session) =>
        _timeToLive > TimeSpan.Zero && DateTimeOffset.UtcNow - session.UpdatedAt > _timeToLive;

    private IReadOnlyList<ChatMessage> TrimMessages(IReadOnlyList<ChatMessage> messages) =>
        ContextTrimmer.TrimToCount(messages, _maxMessagesPerSession);

    /// <summary>
    /// 在会话数超限时淘汰最久未更新的会话。
    /// </summary>
    /// <remarks>
    /// 常态是“写一个、淘汰一个”，此时只需找出最旧的那一个，
    /// 单趟扫描就够，不必把全部会话排序。
    /// </remarks>
    private void EnforceCapacity()
    {
        var excess = _sessions.Count - _maxSessions;
        if (excess <= 0)
        {
            return;
        }

        var victims = excess == 1
            ? FindOldestSessionKey() is { } oldest ? [oldest] : []
            : _sessions
                .OrderBy(kvp => kvp.Value.UpdatedAt)
                .Take(excess)
                .Select(kvp => kvp.Key)
                .ToArray();

        foreach (var key in victims)
        {
            _sessions.TryRemove(key, out _);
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

        foreach (var kvp in _sessions)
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
