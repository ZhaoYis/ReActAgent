namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示单次 ReAct 任务耗尽了时间预算而未能完成。
/// </summary>
/// <remarks>
/// 该异常与"用户主动取消"是不同的失败语义：
/// 用户取消抛出 <see cref="OperationCanceledException"/>，
/// 而时间预算到期抛出本异常，调用方据此可以给出不同的提示。
/// </remarks>
public sealed class AgentTimeoutException : ReActException
{
    /// <summary>
    /// 使用给定的时间预算初始化异常。
    /// </summary>
    /// <param name="timeout">触发终止的时间预算。</param>
    public AgentTimeoutException(TimeSpan timeout)
        : base($"ReAct 任务超出时间预算 {timeout}，已中止执行。")
    {
        Timeout = timeout;
    }

    /// <summary>
    /// 获取触发终止的时间预算。
    /// </summary>
    public TimeSpan Timeout { get; }
}
