namespace ReActAgent.Mcp;

/// <summary>
/// 标识 MCP 客户端支持的传输方式。
/// </summary>
/// <remarks>
/// 配置文件中仍以字符串表达传输方式（便于手写配置），
/// 但进入代码后一律使用本枚举，避免字符串分支在多处重复出现。
/// </remarks>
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
