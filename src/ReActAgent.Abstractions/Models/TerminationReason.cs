namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 标识循环终止的原因。
/// </summary>
public enum TerminationReason
{
    /// <summary>尚未终止。</summary>
    None = 0,

    /// <summary>模型给出了最终答案，属于正常收敛。</summary>
    FinalAnswer = 1,

    /// <summary>达到迭代上限。</summary>
    MaxIterations = 2,

    /// <summary>连续工具错误次数超过阈值。</summary>
    ConsecutiveErrors = 3,

    /// <summary>收到外部取消信号。</summary>
    ExternalSignal = 4,

    /// <summary>工具要求转交给另一个代理，本轮提前结束。</summary>
    Handoff = 5,
}
