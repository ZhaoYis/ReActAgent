namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 抽象"如何从当前上下文推导出下一步行动"的策略。
/// </summary>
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
