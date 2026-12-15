using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 抽象解析并执行工具调用的能力。
/// </summary>
public interface IToolExecutor
{
    /// <summary>
    /// 执行一批工具调用。
    /// </summary>
    /// <param name="calls">待执行的调用请求。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的执行。</param>
    /// <returns>与输入一一对应的执行结果；顺序与输入一致。</returns>
    /// <exception cref="OperationCanceledException">调用方取消时抛出。</exception>
    Task<IReadOnlyList<ToolResult>> ExecuteAsync(
        IReadOnlyList<ToolCall> calls,
        CancellationToken ct = default);

    /// <summary>
    /// 在指定会话上下文中执行一批工具调用。
    /// </summary>
    /// <param name="calls">待执行的调用请求。</param>
    /// <param name="sessionId">会话标识；用于查询该会话内已授权的工具，可为 <see langword="null"/>。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的执行。</param>
    /// <returns>与输入一一对应的执行结果；顺序与输入一致。</returns>
    /// <exception cref="OperationCanceledException">调用方取消时抛出。</exception>
    Task<IReadOnlyList<ToolResult>> ExecuteAsync(
        IReadOnlyList<ToolCall> calls,
        string? sessionId,
        CancellationToken ct = default);

    /// <summary>
    /// 执行一次已获用户明确批准的工具调用。
    /// </summary>
    /// <param name="call">已获批准的工具调用。</param>
    /// <param name="sessionId">会话标识；授权记录以会话为界。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>该次调用的执行结果。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="ArgumentException"><paramref name="sessionId"/> 为空时抛出。</exception>
    Task<ToolResult> ExecuteApprovedAsync(ToolCall call, string sessionId, CancellationToken ct);
}
