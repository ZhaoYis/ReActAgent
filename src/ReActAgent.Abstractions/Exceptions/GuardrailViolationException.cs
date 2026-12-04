namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示任务因护栏判定而被拒绝。
/// </summary>
/// <remarks>
/// 护栏命中不是程序错误：输入被准入检查拒绝，或输出被校验拒绝。
/// 异常中携带判定原因，便于宿主向用户解释"为什么没有结果"。
/// </remarks>
public sealed class GuardrailViolationException : ReActException
{
    /// <summary>
    /// 初始化护栏拒绝异常。
    /// </summary>
    /// <param name="stage">护栏作用阶段：<c>input</c> 或 <c>output</c>。</param>
    /// <param name="reason">判定给出的拒绝原因。</param>
    /// <exception cref="ArgumentException"><paramref name="reason"/> 为空时抛出。</exception>
    public GuardrailViolationException(string stage, string reason)
        : base(BuildMessage(stage, reason))
    {
        Stage = stage;
        Reason = reason;
    }

    /// <summary>
    /// 构造异常说明，并在构造阶段完成参数校验。
    /// </summary>
    /// <param name="stage">护栏作用阶段。</param>
    /// <param name="reason">判定给出的拒绝原因。</param>
    /// <returns>异常说明文本。</returns>
    private static string BuildMessage(string stage, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stage);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return $"护栏在{stage}阶段拒绝了本次任务：{reason}";
    }

    /// <summary>
    /// 获取护栏作用阶段。
    /// </summary>
    public string Stage { get; }

    /// <summary>
    /// 获取判定给出的拒绝原因。
    /// </summary>
    public string Reason { get; }
}
