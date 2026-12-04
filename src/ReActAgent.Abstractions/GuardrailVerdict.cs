namespace ReActAgent.Abstractions;

/// <summary>
/// 表示一次护栏判定的结果。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>判定必须是同步且无副作用的纯函数式检查，
/// 便于宿主在测试中直接替换实现。</para>
/// <para><b>线程安全：</b>实现必须保证并发调用安全。</para>
/// </remarks>
public sealed record GuardrailVerdict
{
    /// <summary>
    /// 获取放行的判定结果。
    /// </summary>
    public static GuardrailVerdict Allow { get; } = new() { IsAllowed = true };

    /// <summary>
    /// 获取是否放行。
    /// </summary>
    public bool IsAllowed { get; init; } = true;

    /// <summary>
    /// 获取拒绝原因；放行时为 <see langword="null"/>。
    /// </summary>
    public string? Reason { get; init; }

    /// <summary>
    /// 构造一个带原因的拒绝结果。
    /// </summary>
    /// <param name="reason">拒绝原因。</param>
    /// <returns>拒绝判定结果。</returns>
    public static GuardrailVerdict Deny(string reason) =>
        new() { IsAllowed = false, Reason = reason };
}
