namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示会话存储在读写过程中发生了无法恢复的错误。
/// </summary>
/// <remarks>
/// 该异常由 <c>ISessionStore</c> 的持久化实现抛出，
/// 用于区分"存储不可用/数据损坏"与"业务逻辑失败"：
/// 前者必须让调用方感知（静默当成空会话会丢掉用户的历史对话），
/// 后者可安全降级。
/// </remarks>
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
