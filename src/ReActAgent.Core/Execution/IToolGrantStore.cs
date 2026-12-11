using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 抽象"某个工具在某个会话中已被授权"的记录。
/// </summary>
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
