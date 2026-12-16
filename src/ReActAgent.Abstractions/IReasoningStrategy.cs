using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象"如何从当前上下文推导出下一步行动"的策略。
/// </summary>
public interface IReasoningStrategy
{
    /// <summary>
    /// 获取策略对应的推理模式。
    /// </summary>
    /// <remarks>
    /// 工厂据此在多个策略中挑出与目标模式匹配的那一个：
    /// 模式是策略与推理模式之间唯一需要对齐的约定。
    /// </remarks>
    ReActMode Mode { get; }

    /// <summary>
    /// 基于当前上下文推导下一步行动。
    /// </summary>
    /// <param name="context">推理上下文，包含消息历史、可用工具与增量回调。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的推理。</param>
    /// <returns>本次推理的产出。</returns>
    Task<ReasoningStep> NextStepAsync(ReasoningContext context, CancellationToken ct = default);
}
