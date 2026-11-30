namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// ReAct 框架所有异常的基类。
/// </summary>
/// <remarks>
/// 捕获该基类即可区分"框架可预期的失败"与"未预期的编程错误"：
/// 前者可安全降级（转错误观测回喂模型），后者必须让异常冒泡。
/// </remarks>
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
