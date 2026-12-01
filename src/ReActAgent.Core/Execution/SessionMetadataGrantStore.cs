using System.Text.Json;
using ReActAgent.Abstractions;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 把授权记录存放在会话元数据中的实现。
/// </summary>
/// <remarks>
/// <para><b>为什么复用会话元数据：</b>授权天然是会话级状态，
/// 而 <see cref="Abstractions.Models.AgentSession.Metadata"/> 已经是为此准备的可扩展字典，
/// 用它承载授权可以让内存存储与文件存储自动获得同样的能力，
/// 不需要为授权单独引入一套持久化机制。</para>
/// <para><b>并发：</b>授权记录的读写通过会话存储的原子更新接口完成，
/// 并发授权不会互相覆盖。</para>
/// </remarks>
public sealed class SessionMetadataGrantStore : IToolGrantStore
{
    /// <summary>
    /// 会话元数据中承载授权列表的键名。
    /// </summary>
    public const string MetadataKey = "grant.tools";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly ISessionStore _sessions;

    /// <summary>
    /// 使用给定的会话存储初始化授权记录。
    /// </summary>
    /// <param name="sessions">会话存储。</param>
    /// <exception cref="ArgumentNullException"><paramref name="sessions"/> 为 <see langword="null"/> 时抛出。</exception>
    public SessionMetadataGrantStore(ISessionStore sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);

        _sessions = sessions;
    }

    /// <summary>
    /// 判断指定会话是否已授权某个工具。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="toolName">工具名。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>已授权返回 <see langword="true"/>。</returns>
    public async Task<bool> IsGrantedAsync(
        string sessionId,
        string toolName,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolName);

        var session = await _sessions.GetOrCreateAsync(sessionId, ct).ConfigureAwait(false);

        return ReadGrants(session).Contains(toolName, StringComparer.Ordinal);
    }

    /// <summary>
    /// 为指定会话授权某个工具。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="toolName">工具名。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>表示异步授权操作的任务。</returns>
    public Task GrantAsync(string sessionId, string toolName, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolName);

        return UpdateAsync(sessionId, grants =>
        {
            if (!grants.Contains(toolName, StringComparer.Ordinal))
            {
                grants.Add(toolName);
            }
        }, ct);
    }

    /// <summary>
    /// 撤销指定会话对某个工具的授权。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="toolName">工具名。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>表示异步撤销操作的任务。</returns>
    public Task RevokeAsync(string sessionId, string toolName, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolName);

        return UpdateAsync(sessionId, grants => grants.Remove(toolName), ct);
    }

    /// <summary>
    /// 以原子方式更新会话中的授权列表。
    /// </summary>
    private async Task UpdateAsync(string sessionId, Action<List<string>> mutate, CancellationToken ct)
    {
        await _sessions.UpdateAsync(
            sessionId,
            session =>
            {
                var grants = ReadGrants(session);
                mutate(grants);

                var metadata = new Dictionary<string, string>(session.Metadata, StringComparer.Ordinal)
                {
                    [MetadataKey] = JsonSerializer.Serialize(grants, SerializerOptions),
                };

                return session with { Metadata = metadata };
            },
            ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 从会话元数据中读出授权列表。
    /// </summary>
    /// <param name="session">会话快照。</param>
    /// <returns>已授权的工具名列表；没有记录时返回空列表。</returns>
    /// <remarks>
    /// 元数据内容损坏时按"没有授权"处理：
    /// 授权记录解析失败不该让会话不可用，代价只是多问一次。
    /// </remarks>
    private static List<string> ReadGrants(Abstractions.Models.AgentSession session)
    {
        if (!session.Metadata.TryGetValue(MetadataKey, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<List<string>>(raw, SerializerOptions);

            return parsed is null ? [] : [.. parsed.Where(item => !string.IsNullOrWhiteSpace(item))];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
