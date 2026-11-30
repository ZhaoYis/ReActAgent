namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示工具执行过程中发生了无法恢复的错误。
/// </summary>
/// <remarks>
/// 该异常会被 <c>ToolExecutor</c> 捕获并转换为错误观测回喂模型，
/// 使 Agent 能够基于错误信息自我纠正，而不是直接终止整个流程。
/// </remarks>
public sealed class ToolExecutionException : ReActException
{
    /// <summary>
    /// 使用给定的错误说明初始化异常。
    /// </summary>
    /// <param name="message">说明失败原因的错误说明。</param>
    public ToolExecutionException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// 使用给定的错误说明与内部异常初始化异常。
    /// </summary>
    /// <param name="message">说明失败原因的错误说明。</param>
    /// <param name="innerException">导致本次失败的内部异常。</param>
    public ToolExecutionException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// 获取执行失败的工具名。
    /// </summary>
    public string? ToolName { get; init; }
}
