namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示服务端的响应不符合约定的协议结构，无法被解析为领域模型。
/// </summary>
public sealed class ProtocolException : ReActException
{
    /// <summary>
    /// 使用给定的错误说明初始化异常。
    /// </summary>
    /// <param name="message">说明协议预期与实际偏差的错误说明。</param>
    public ProtocolException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// 使用给定的错误说明与内部异常初始化异常。
    /// </summary>
    /// <param name="message">说明协议预期与实际偏差的错误说明。</param>
    /// <param name="innerException">导致解析失败的内部异常。</param>
    public ProtocolException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
