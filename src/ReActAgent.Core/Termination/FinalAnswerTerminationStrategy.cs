using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Termination;

/// <summary>
/// 在模型给出最终答案时终止循环。
/// </summary>
public sealed class FinalAnswerTerminationStrategy : ITerminationStrategy
{
    /// <summary>
    /// 判断当前状态下是否应当终止循环。
    /// </summary>
    /// <param name="context">当前上下文。</param>
    /// <returns>给出最终答案时返回终止判定，否则返回继续。</returns>
    public TerminationDecision ShouldTerminate(TerminationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.HasFinalAnswer
            ? TerminationDecision.Stop(TerminationReason.FinalAnswer, "模型已给出最终答案。")
            : TerminationDecision.Continue;
    }
}
