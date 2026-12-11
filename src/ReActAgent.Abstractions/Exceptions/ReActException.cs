namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// ReAct 框架所有异常的基类。
/// </summary>
public class ReActException : Exception
{
    /// <summary>
    /// 使用给定的错误说明初始化异常。
    /// </summary>
    /// <param name="message">包含必要上下文（如工具名、模型名）的错误说明。</param>
    public ReActException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// 使用给定的错误说明与内部异常初始化异常。
    /// </summary>
    /// <param name="message">包含必要上下文的错误说明。</param>
    /// <param name="innerException">导致本次失败的内部异常。</param>
    public ReActException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
