namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 标识一次推理的产出类型。
/// </summary>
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
