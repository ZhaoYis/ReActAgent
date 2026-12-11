namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示单次 ReAct 任务耗尽了时间预算而未能完成。
/// </summary>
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
