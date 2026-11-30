namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示调用模型服务失败，且重试次数已耗尽。
/// </summary>
public sealed class ModelInvocationException : ReActException
{
    /// <summary>
    /// 使用给定的错误说明初始化异常。
    /// </summary>
    /// <param name="message">包含模型名与失败原因的错误说明。</param>
    public ModelInvocationException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// 使用给定的错误说明与内部异常初始化异常。
    /// </summary>
    /// <param name="message">包含模型名与失败原因的错误说明。</param>
    /// <param name="innerException">导致本次失败的内部异常，通常是 HTTP 或网络异常。</param>
    public ModelInvocationException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// 获取服务端返回的 HTTP 状态码；未发生 HTTP 调用失败时为 <see langword="null"/>。
    /// </summary>
    public int? StatusCode { get; init; }

    /// <summary>
    /// 获取发起调用时使用的模型标识；未知时为 <see langword="null"/>。
    /// </summary>
    public string? Model { get; init; }
}
