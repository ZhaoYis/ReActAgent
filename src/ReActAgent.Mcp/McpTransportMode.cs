namespace ReActAgent.Mcp;

/// <summary>
/// 标识 MCP 客户端支持的传输方式。
/// </summary>
internal enum McpTransportMode
{
    /// <summary>
    /// 未知传输方式，作为枚举的占位值。
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 启动子进程，通过其标准输入输出通信。
    /// </summary>
    Stdio = 1,

    /// <summary>
    /// HTTP 传输并自动探测：优先 Streamable HTTP，服务端不支持时回退 SSE。
    /// </summary>
    Http = 2,

    /// <summary>
    /// 强制使用旧版 SSE 传输。
    /// </summary>
    Sse = 3,

    /// <summary>
    /// 强制使用 Streamable HTTP 传输。
    /// </summary>
    StreamableHttp = 4,
}
