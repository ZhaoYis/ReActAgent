namespace ReActAgent.Core.Termination;

/// <summary>
/// 在连续工具错误次数超过阈值时终止循环。
/// </summary>
/// <remarks>
/// 该策略用于防止模型在同一个必然失败的工具上反复重试，空耗预算与时间。
/// </remarks>
public sealed class ConsecutiveErrorTerminationStrategy : ITerminationStrategy
{
    private readonly int _maxConsecutiveErrors;

    /// <summary>
    /// 使用给定的阈值初始化策略。
    /// </summary>
    /// <param name="maxConsecutiveErrors">连续错误次数阈值；小于 1 表示不启用该策略。</param>
    public ConsecutiveErrorTerminationStrategy(int maxConsecutiveErrors)
    {
        _maxConsecutiveErrors = maxConsecutiveErrors;
    }

    /// <summary>
    /// 判断当前状态下是否应当终止循环。
    /// </summary>
    /// <param name="context">当前上下文。</param>
    /// <returns>连续错误次数达到阈值时返回终止判定，否则返回继续。</returns>
    public TerminationDecision ShouldTerminate(TerminationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return _maxConsecutiveErrors > 0 && context.ConsecutiveErrors >= _maxConsecutiveErrors
            ? TerminationDecision.Stop(
                TerminationReason.ConsecutiveErrors,
                $"连续工具错误 {context.ConsecutiveErrors} 次，已达阈值 {_maxConsecutiveErrors}。")
            : TerminationDecision.Continue;
    }
}
