using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 抽象"某个工具在某个会话中已被授权"的记录。
/// </summary>
/// <remarks>
/// <para><b>用途：</b>避免同一个会话里同一种危险工具被反复追问；
/// 一次授权只对同一会话内的同一工具生效，不跨会话、不跨工具。</para>
/// <para><b>契约：</b>实现必须保证授权记录的读写是原子的，
/// 并发授权不会互相覆盖。</para>
/// <para><b>线程安全：</b>实现必须允许并发调用。</para>
/// </remarks>
public interface IToolGrantStore
{
    /// <summary>
    /// 判断指定会话是否已授权某个工具。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="toolName">工具名。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>已授权返回 <see langword="true"/>。</returns>
    Task<bool> IsGrantedAsync(string sessionId, string toolName, CancellationToken ct = default);

    /// <summary>
    /// 为指定会话授权某个工具。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="toolName">工具名。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>表示异步授权操作的任务。</returns>
    Task GrantAsync(string sessionId, string toolName, CancellationToken ct = default);

    /// <summary>
    /// 撤销指定会话对某个工具的授权。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="toolName">工具名。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>表示异步撤销操作的任务。</returns>
    Task RevokeAsync(string sessionId, string toolName, CancellationToken ct = default);
}
