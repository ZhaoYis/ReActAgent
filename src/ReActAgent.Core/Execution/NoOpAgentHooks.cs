using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 什么都不做的钩子实现，用作默认装配。
/// </summary>
public sealed class NoOpAgentHooks : IAgentHooks
{
    /// <summary>
    /// 获取共享的实例；本实现无可变状态，可安全共享。
    /// </summary>
    public static NoOpAgentHooks Instance { get; } = new();

    /// <summary>
    /// 在工具执行前被调用；默认一律放行。
    /// </summary>
    /// <param name="call">即将执行的工具调用。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>始终返回 <see langword="true"/>。</returns>
    public Task<bool> OnBeforeToolCallAsync(ToolCall call, CancellationToken ct = default)
    {
        return Task.FromResult(true);
    }

    /// <summary>
    /// 在工具执行后被调用；默认不做任何事。
    /// </summary>
    /// <param name="call">已执行的工具调用。</param>
    /// <param name="result">工具执行结果。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>已完成的任务。</returns>
    public Task OnAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// 在每轮推理完成后被调用；默认不做任何事。
    /// </summary>
    /// <param name="thought">本轮推理产出的思考文本。</param>
    /// <param name="toolCalls">本轮请求的工具调用集合。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>已完成的任务。</returns>
    public Task OnReasoningCompletedAsync(
        string thought,
        IReadOnlyList<ToolCall> toolCalls,
        CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// 在任务终止前被调用；默认不做任何事。
    /// </summary>
    /// <param name="reason">终止原因标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>已完成的任务。</returns>
    public Task OnBeforeTerminationAsync(string reason, CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// 在给出最终答案后被调用；默认不做任何事。
    /// </summary>
    /// <param name="answer">最终答案文本。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>已完成的任务。</returns>
    public Task OnFinalAnswerAsync(string answer, CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// 在最终答案交付前被调用；默认原样返回，不做任何改写。
    /// </summary>
    /// <param name="answer">模型给出的最终答案。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>原样返回 <paramref name="answer"/>。</returns>
    public Task<string?> OnRewriteFinalAnswerAsync(string answer, CancellationToken ct = default)
    {
        return Task.FromResult<string?>(answer);
    }
}
