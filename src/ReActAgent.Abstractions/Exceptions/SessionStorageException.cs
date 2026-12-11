namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示会话存储在读写过程中发生了无法恢复的错误。
/// </summary>
public sealed class SessionStorageException : ReActException
{
    /// <summary>
    /// 使用给定的错误说明初始化异常。
    /// </summary>
    /// <param name="message">包含会话标识与失败原因的错误说明。</param>
    public SessionStorageException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// 使用给定的错误说明与内部异常初始化异常。
    /// </summary>
    /// <param name="message">包含会话标识与失败原因的错误说明。</param>
    /// <param name="innerException">导致本次失败的内部异常。</param>
    public SessionStorageException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// 获取本次失败涉及的会话标识；不涉及具体会话时为 <see langword="null"/>。
    /// </summary>
    public string? SessionId { get; init; }
}
