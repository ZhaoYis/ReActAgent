using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象 ReAct 循环的终止条件。
/// </summary>
public interface ITerminationStrategy
{
    /// <summary>
    /// 判断当前状态下是否应当终止循环。
    /// </summary>
    /// <param name="context">当前上下文。</param>
    /// <returns>终止判定结果。</returns>
    TerminationDecision ShouldTerminate(TerminationContext context);
}
