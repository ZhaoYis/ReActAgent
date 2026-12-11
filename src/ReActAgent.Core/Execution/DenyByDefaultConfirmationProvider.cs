using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 一律拒绝的确认器，用作库的默认实现。
/// </summary>
public sealed class DenyByDefaultConfirmationProvider : IConfirmationProvider
{
    /// <summary>
    /// 获取共享的实例；本实现无可变状态，可安全共享。
    /// </summary>
    public static DenyByDefaultConfirmationProvider Instance { get; } = new();

    /// <summary>
    /// 询问是否允许执行指定的工具调用；本实现一律拒绝。
    /// </summary>
    /// <param name="call">待确认的工具调用。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>始终返回 <see langword="false"/>。</returns>
    public Task<bool> ConfirmAsync(ToolCall call, CancellationToken ct = default) =>
        Task.FromResult(false);
}
