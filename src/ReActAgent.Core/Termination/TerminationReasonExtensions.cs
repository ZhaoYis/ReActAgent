using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Termination;

/// <summary>
/// 提供 <see cref="TerminationReason"/> 的稳定外部表示。
/// </summary>
public static class TerminationReasonExtensions
{
    /// <summary>
    /// 把终止原因转换为稳定的外部标识。
    /// </summary>
    /// <param name="reason">终止原因。</param>
    /// <returns>对应的 snake_case 标识。</returns>
    /// <remarks>
    /// 枚举成员逐个列出：新增成员若漏掉映射，会被
    /// <c>TerminationTests.ToWireName_枚举新增成员_全部都有对应标识</c> 用例拦下，
    /// 而不是静默落成 <c>none</c>。末尾的兜底分支只覆盖越界的枚举值。
    /// </remarks>
    public static string ToWireName(this TerminationReason reason) => reason switch
    {
        TerminationReason.None => "none",
        TerminationReason.FinalAnswer => "final_answer",
        TerminationReason.MaxIterations => "max_iterations",
        TerminationReason.ConsecutiveErrors => "consecutive_errors",
        TerminationReason.ExternalSignal => "external_signal",
        TerminationReason.Handoff => "handoff",
        _ => "none",
    };
}
