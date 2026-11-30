namespace ReActAgent.Core.Termination;

/// <summary>
/// 抽象 ReAct 循环的终止条件。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现必须是无状态的纯判定，不得修改传入的上下文，
/// 也不得产生副作用——终止判定可能在同一轮被多次调用。</para>
/// <para><b>线程安全：</b>实现应允许被并发调用。</para>
/// </remarks>
public interface ITerminationStrategy
{
    /// <summary>
    /// 判断当前状态下是否应当终止循环。
    /// </summary>
    /// <param name="context">当前上下文。</param>
    /// <returns>终止判定结果。</returns>
    TerminationDecision ShouldTerminate(TerminationContext context);
}
