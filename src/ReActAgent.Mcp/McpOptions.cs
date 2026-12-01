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
