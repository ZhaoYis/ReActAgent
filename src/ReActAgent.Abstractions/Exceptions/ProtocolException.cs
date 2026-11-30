namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示服务端的响应不符合约定的协议结构，无法被解析为领域模型。
/// </summary>
/// <remarks>
/// 常见触发场景：响应体不是合法 JSON、缺少必填字段、数据类型与协议不符。
/// 该异常意味着"协议兼容性"而非"服务不可用"，重试同一请求通常无法解决。
/// </remarks>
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
