namespace ReActAgent.Mcp;

/// <summary>
/// 描述一个已连接的 MCP 服务器。
/// </summary>
/// <param name="Client">该服务器的客户端。</param>
public sealed record McpServerEntry(McpClient Client);
