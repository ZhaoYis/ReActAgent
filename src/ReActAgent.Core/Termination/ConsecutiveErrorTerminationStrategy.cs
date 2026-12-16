using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Termination;

/// <summary>
/// 在连续工具错误次数超过阈值时终止循环。
/// </summary>
public sealed class ConsecutiveErrorTerminationStrategy : ITerminationStrategy
{
    private readonly int _maxConsecutiveErrors;

    /// <summary>
    /// 使用运行参数中的连续错误阈值初始化策略。
    /// </summary>
    /// <param name="options">运行参数；阈值小于 1 表示不启用该策略。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public ConsecutiveErrorTerminationStrategy(IOptions<AgentOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _maxConsecutiveErrors = options.Value.MaxConsecutiveErrors;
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
