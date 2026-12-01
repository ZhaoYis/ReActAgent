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
    /// 获取或设置传输协议。
    /// </summary>
    /// <remarks>
    /// 支持 <c>stdio</c>、<c>http</c> / <c>https</c>（自动探测：优先 Streamable HTTP，
    /// 服务端不支持时回退 SSE）、<c>sse</c> 与 <c>streamable-http</c>。
    /// </remarks>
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
    /// <remarks>
    /// 子进程默认继承宿主的环境变量，此处追加的是覆盖或新增项。
    /// </remarks>
    public IDictionary<string, string> Environment { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// 获取或设置建立连接与完成握手的超时秒数。
    /// </summary>
    /// <remarks>
    /// 该值只作用于连接建立与初始化握手；
    /// 单次工具调用的超时由 Agent 侧的 <c>Agent:ToolTimeout</c> 控制。
    /// </remarks>
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// 获取或设置 stdio 传输启动子进程时的工作目录。
    /// </summary>
    /// <remarks>
    /// 留空表示继承宿主当前目录。
    /// </remarks>
    public string? WorkingDirectory { get; set; }

    /// <summary>
    /// 获取或设置 http 传输附加的请求头。
    /// </summary>
    /// <remarks>
    /// 典型用途是传递租户标识或网关鉴权头；密钥类内容应改用
    /// <see cref="OAuth"/> 或环境变量，不要写进配置文件。
    /// </remarks>
    public IDictionary<string, string> Headers { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 获取或设置 http 传输要恢复的会话标识。
    /// </summary>
    /// <remarks>
    /// 留空表示新建会话。填写此前会话返回的标识即可在进程重启后恢复该会话，
    /// 适用于 Streamable HTTP 传输。
    /// </remarks>
    public string? SessionId { get; set; }

    /// <summary>
    /// 获取或设置 http 传输的 OAuth 鉴权配置。
    /// </summary>
    /// <remarks>
    /// 留空表示不使用 OAuth。授权服务器由 MCP 端点按协议自动发现。
    /// </remarks>
    public McpOAuthOptions? OAuth { get; set; }
}
