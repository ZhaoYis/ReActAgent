namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 标识一次推理的产出类型。
/// </summary>
/// <remarks>
/// 推理策略只有两种终态，Agent 主循环据此决定"执行工具"还是"收敛答案"；
/// <see cref="Unknown"/> 是协议解析失败时的中间信号，不代表正常终态。
/// </remarks>
public enum ReasoningStepKind
{
    /// <summary>
    /// 模型回复未能解析出任何行动或最终答案，通常意味着模型没有遵守协议格式。
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 产出了一次或多次工具调用请求。
    /// </summary>
    Action = 1,

    /// <summary>
    /// 产出了最终答案，循环应当终止。
    /// </summary>
    FinalAnswer = 2,
}
