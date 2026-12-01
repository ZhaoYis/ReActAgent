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
    public static string ToWireName(this TerminationReason reason) => reason switch
    {
        TerminationReason.FinalAnswer => "final_answer",
        TerminationReason.MaxIterations => "max_iterations",
        TerminationReason.ConsecutiveErrors => "consecutive_errors",
        TerminationReason.ExternalSignal => "external_signal",
        _ => "none",
    };
}
