using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象会话状态的持久化存储。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现必须保证同一 <c>sessionId</c> 的读改写是原子的，
/// 避免并发续接同一会话时丢失消息。</para>
/// <para><b>生命周期：</b>实现需自行定义过期与容量淘汰策略。</para>
/// <para><b>线程安全：</b>实现必须允许并发访问。</para>
/// </remarks>
public interface ISessionStore
{
    /// <summary>
    /// 获取指定会话；会话不存在时创建一个空会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话快照。</returns>
    Task<AgentSession> GetOrCreateAsync(string sessionId, CancellationToken ct = default);

    /// <summary>
    /// 保存会话快照，覆盖同标识的既有版本。
    /// </summary>
    /// <param name="session">待保存的会话快照。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>表示异步保存操作的任务。</returns>
    Task SaveAsync(AgentSession session, CancellationToken ct = default);

    /// <summary>
    /// 以原子方式更新指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="updater">基于当前会话产生新会话的更新函数。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>更新后的会话快照。</returns>
    /// <remarks>
    /// 与"读取—修改—保存"三步写法相比，本方法能保证同一会话的并发更新不会相互覆盖。
    /// </remarks>
    Task<AgentSession> UpdateAsync(
        string sessionId,
        Func<AgentSession, AgentSession> updater,
        CancellationToken ct = default);

    /// <summary>
    /// 列出当前全部会话标识。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话标识集合。</returns>
    Task<IReadOnlyList<string>> ListSessionIdsAsync(CancellationToken ct = default);

    /// <summary>
    /// 删除指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话原本存在返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    Task<bool> RemoveAsync(string sessionId, CancellationToken ct = default);
}
