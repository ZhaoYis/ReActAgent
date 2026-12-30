namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一次终止判定的结果。
/// </summary>
public sealed record TerminationDecision
{
    /// <summary>
    /// 获取是否应当终止循环。
    /// </summary>
    public bool ShouldTerminate { get; init; }

    /// <summary>
    /// 获取终止原因；未终止时为 <see cref="TerminationReason.None"/>。
    /// </summary>
    public TerminationReason Reason { get; init; }

    /// <summary>
    /// 获取终止的补充说明，用于写入轨迹与日志。
    /// </summary>
    public string? Detail { get; init; }

    /// <summary>
    /// 获取表示"继续循环"的判定结果。
    /// </summary>
    public static TerminationDecision Continue { get; } = new();

    /// <summary>
    /// 创建表示"终止循环"的判定结果。
    /// </summary>
    /// <param name="reason">终止原因。</param>
    /// <param name="detail">可选的补充说明。</param>
    /// <returns>终止判定结果。</returns>
    public static TerminationDecision Stop(TerminationReason reason, string? detail = null)
    {
        return new TerminationDecision { ShouldTerminate = true, Reason = reason, Detail = detail };
    }
}
