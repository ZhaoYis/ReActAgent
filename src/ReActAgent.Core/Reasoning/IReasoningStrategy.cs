namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 抽象"如何从当前上下文推导出下一步行动"的策略。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现必须产出 <see cref="ReasoningStepKind.Action"/> 或
/// <see cref="ReasoningStepKind.FinalAnswer"/> 两种终态之一，
/// 不得返回其他类型，也不得以返回空集合表示"无事可做"。</para>
/// <para><b>线程安全：</b>实现应允许被并发调用；策略实例通常为进程级单例。</para>
/// <para><b>失败语义：</b>调用模型失败时允许抛出
/// <see cref="Abstractions.Exceptions.ModelInvocationException"/>，由 Agent 统一重试。</para>
/// </remarks>
public interface IReasoningStrategy
{
    /// <summary>
    /// 基于当前上下文推导下一步行动。
    /// </summary>
    /// <param name="context">推理上下文，包含消息历史、可用工具与增量回调。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的推理。</param>
    /// <returns>本次推理的产出。</returns>
    Task<ReasoningStep> NextStepAsync(ReasoningContext context, CancellationToken ct = default);
}
