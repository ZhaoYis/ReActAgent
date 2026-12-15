using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 抽象一次工具调用是否允许执行的判定。
/// </summary>
/// <remarks>
/// <para>判定与执行是两件事：执行器负责跑工具并把结果转成观测，
/// 判定器负责钩子否决、人工确认与会话级授权。分开之后，
/// 判定策略可以单独替换或测试，不必连带整个执行器。</para>
/// </remarks>
public interface IToolCallGuard
{
    /// <summary>
    /// 判断一次工具调用是否允许执行。
    /// </summary>
    /// <param name="tool">将要执行的工具。</param>
    /// <param name="call">待执行的调用。</param>
    /// <param name="sessionId">会话标识；用于查询已授权的工具，可为 <see langword="null"/>。</param>
    /// <param name="approvalGranted">当前挂起调用已通过用户明确批准时为 <see langword="true"/>。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>允许执行返回判定结果；被拒绝时携带原因。</returns>
    Task<GuardDecision> EvaluateAsync(
        ITool tool,
        ToolCall call,
        string? sessionId,
        bool approvalGranted,
        CancellationToken ct);

    /// <summary>
    /// 通知宿主钩子工具调用已完成。
    /// </summary>
    /// <param name="call">已执行的调用。</param>
    /// <param name="result">工具执行结果（已按上限截断）。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    Task NotifyAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct);
}
