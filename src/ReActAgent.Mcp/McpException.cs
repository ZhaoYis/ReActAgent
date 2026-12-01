using ReActAgent.Abstractions.Exceptions;

namespace ReActAgent.Mcp;

/// <summary>
/// 表示 MCP 协议交互过程中发生的错误。
/// </summary>
public sealed class McpException : ReActException
{
    /// <summary>
    /// 使用给定的错误说明初始化异常。
    /// </summary>
    /// <param name="message">说明失败原因的错误说明。</param>
    public McpException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// 使用给定的错误说明与内部异常初始化异常。
    /// </summary>
    /// <param name="message">说明失败原因的错误说明。</param>
    /// <param name="innerException">导致本次失败的内部异常。</param>
    public McpException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// 使用给定的错误说明与服务器名称初始化异常。
    /// </summary>
    /// <param name="message">说明失败原因的错误说明。</param>
    /// <param name="serverName">发生错误的 MCP 服务器名称。</param>
    public McpException(string message, string serverName)
        : base(message)
    {
        ServerName = serverName;
    }

    /// <summary>
    /// 使用给定的错误说明、内部异常与服务器名称初始化异常。
    /// </summary>
    /// <param name="message">说明失败原因的错误说明。</param>
    /// <param name="innerException">导致本次失败的内部异常。</param>
    /// <param name="serverName">发生错误的 MCP 服务器名称。</param>
    public McpException(string message, Exception? innerException, string? serverName)
        : base(message, innerException)
    {
        ServerName = serverName;
    }

    /// <summary>
    /// 获取发生错误的服务器名称。
    /// </summary>
    public string? ServerName { get; }
}
