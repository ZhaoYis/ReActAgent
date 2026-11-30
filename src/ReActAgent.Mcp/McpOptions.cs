namespace ReActAgent.Mcp;

/// <summary>
/// 配置 MCP 客户端接入的服务器列表。
/// </summary>
/// <remarks>
/// 对应配置文件的 <c>Mcp</c> 段。MCP 是可插拔的工具来源：
/// 服务器提供的工具与内置工具在 Agent 侧完全等价。
/// </remarks>
public sealed class McpOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Mcp";

    /// <summary>
    /// 获取或设置是否启用 MCP。
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// 获取要接入的 MCP 服务器列表。
    /// </summary>
    public IList<McpServerOptions> Servers { get; } = [];
}

/// <summary>
/// 描述一个 MCP 服务器的连接方式。
/// </summary>
public sealed class McpServerOptions
{
    /// <summary>
    /// 获取或设置服务器名称，用于给工具名加前缀避免冲突。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置传输协议，支持 <c>stdio</c> 与 <c>http</c>。
    /// </summary>
    public string Transport { get; set; } = "stdio";

    /// <summary>
    /// 获取或设置 stdio 传输要启动的可执行文件路径。
    /// </summary>
    public string? Command { get; set; }

    /// <summary>
    /// 获取或设置 stdio 传输启动命令时附带的参数。
    /// </summary>
    public IList<string> Arguments { get; } = [];

    /// <summary>
    /// 获取或设置 http 传输要访问的端点地址。
    /// </summary>
    public string? Url { get; set; }

    /// <summary>
    /// 获取或设置传给子进程的环境变量。
    /// </summary>
    public IDictionary<string, string> Environment { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// 获取或设置单次请求的超时秒数。
    /// </summary>
    public int TimeoutSeconds { get; set; } = 30;
}
