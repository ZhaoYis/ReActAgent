namespace ReActAgent.Core.Termination;

/// <summary>
/// 把多个终止条件组合为一个。
/// </summary>
/// <remarks>
/// 任一子策略判定终止即终止；判定结果取第一个命中的子策略，
/// 保证终止原因在多次调用之间保持稳定可预测。
/// </remarks>
public sealed class CompositeTerminationStrategy : ITerminationStrategy
{
    private readonly IReadOnlyList<ITerminationStrategy> _strategies;

    /// <summary>
    /// 使用给定的子策略集合初始化组合策略。
    /// </summary>
    /// <param name="strategies">子策略集合，按判定顺序排列。</param>
    /// <exception cref="ArgumentNullException"><paramref name="strategies"/> 为 <see langword="null"/> 时抛出。</exception>
    public CompositeTerminationStrategy(IEnumerable<ITerminationStrategy> strategies)
    {
        ArgumentNullException.ThrowIfNull(strategies);

        _strategies = strategies.ToList();
    }

    /// <summary>
    /// 判断当前状态下是否应当终止循环。
    /// </summary>
    /// <param name="context">当前上下文。</param>
    /// <returns>任一子策略命中时返回其终止判定，否则返回继续。</returns>
    public TerminationDecision ShouldTerminate(TerminationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var strategy in _strategies)
        {
            var decision = strategy.ShouldTerminate(context);
            if (decision.ShouldTerminate)
            {
                return decision;
            }
        }

        return TerminationDecision.Continue;
    }
}
