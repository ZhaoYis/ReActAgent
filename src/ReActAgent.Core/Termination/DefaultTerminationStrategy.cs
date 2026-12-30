using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Termination;

/// <summary>
/// 组合内建终止条件的默认终止策略。
/// </summary>
/// <remarks>
/// 子策略按固定顺序判定：最终答案、迭代上限、连续错误。
/// 任一命中即终止，本类型本身不引入额外配置。
/// </remarks>
public sealed class DefaultTerminationStrategy : ITerminationStrategy
{
    private readonly CompositeTerminationStrategy _inner;

    /// <summary>
    /// 使用运行参数初始化内建终止条件的组合。
    /// </summary>
    /// <param name="options">运行参数；提供迭代上限与连续错误阈值。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public DefaultTerminationStrategy(IOptions<AgentOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _inner = new CompositeTerminationStrategy(
        [
            new FinalAnswerTerminationStrategy(),
            new MaxIterationsTerminationStrategy(options),
            new ConsecutiveErrorTerminationStrategy(options)
        ]);
    }

    /// <summary>
    /// 判断当前状态下是否应当终止循环。
    /// </summary>
    /// <param name="context">当前上下文。</param>
    /// <returns>任一内建条件命中时返回其终止判定，否则返回继续。</returns>
    public TerminationDecision ShouldTerminate(TerminationContext context)
    {
        return _inner.ShouldTerminate(context);
    }
}
