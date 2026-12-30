namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一次工具调用的放行判定结果。
/// </summary>
/// <param name="ErrorName">被拒绝时的稳定错误身份；放行时为 <see langword="null"/>。</param>
/// <param name="Reason">被拒绝的原因；放行时为 <see langword="null"/>。</param>
public readonly record struct GuardDecision(string? ErrorName, string? Reason)
{
    /// <summary>
    /// 获取放行的判定结果。
    /// </summary>
    public static GuardDecision Allowed => new(null, null);

    /// <summary>
    /// 构造一个带原因的拒绝结果。
    /// </summary>
    /// <param name="errorName">稳定错误身份。</param>
    /// <param name="reason">拒绝原因。</param>
    /// <returns>拒绝结果。</returns>
    public static GuardDecision Denied(string errorName, string reason)
    {
        return new GuardDecision(errorName, reason);
    }

    /// <summary>
    /// 获取本次判定是否为放行。
    /// </summary>
    public bool IsAllowed => ErrorName is null;
}
