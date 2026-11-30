namespace ReActAgent.Core.Termination;

/// <summary>
/// 在迭代次数达到上限时终止循环。
/// </summary>
public sealed class MaxIterationsTerminationStrategy : ITerminationStrategy
{
    private readonly int _maxIterations;

    /// <summary>
    /// 使用给定的迭代上限初始化策略。
    /// </summary>
    /// <param name="maxIterations">迭代上限；小于 1 视为 1。</param>
    public MaxIterationsTerminationStrategy(int maxIterations)
    {
        _maxIterations = Math.Max(1, maxIterations);
    }

    /// <summary>
    /// 判断当前状态下是否应当终止循环。
    /// </summary>
    /// <param name="context">当前上下文。</param>
    /// <returns>迭代次数达到上限时返回终止判定，否则返回继续。</returns>
    public TerminationDecision ShouldTerminate(TerminationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Iteration >= _maxIterations
            ? TerminationDecision.Stop(TerminationReason.MaxIterations, $"迭代次数已达上限 {_maxIterations}。")
            : TerminationDecision.Continue;
    }
}
