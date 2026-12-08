namespace ReActAgent.Core.Termination;

/// <summary>
/// 提供 <see cref="TerminationReason"/> 的稳定外部表示。
/// </summary>
/// <remarks>
/// 枚举成员名是 C# 标识符（PascalCase），直接写进轨迹文件会与其它字段的
/// snake_case 风格不一致，而且枚举重命名会静默改变已落盘数据的含义。
/// 因此对外一律使用本扩展给出的固定字符串。
/// </remarks>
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
