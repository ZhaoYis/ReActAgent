using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Termination;

/// <summary>
/// 在迭代次数达到上限时终止循环。
/// </summary>
public sealed class MaxIterationsTerminationStrategy : ITerminationStrategy
{
    private readonly int _maxIterations;

    /// <summary>
    /// 使用运行参数中的迭代上限初始化策略。
    /// </summary>
    /// <param name="options">运行参数；迭代上限小于 1 时按 1 处理。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public MaxIterationsTerminationStrategy(IOptions<AgentOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _maxIterations = Math.Max(1, options.Value.MaxIterations);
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
