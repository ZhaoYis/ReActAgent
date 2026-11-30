using System.Text.Json;

namespace ReActAgent.Mcp;

/// <summary>
/// 描述 MCP 服务器提供的一个工具。
/// </summary>
/// <param name="Name">工具在服务器侧的名称。</param>
/// <param name="Description">工具用途说明。</param>
/// <param name="InputSchema">参数的 JSON Schema。</param>
public sealed record McpToolDescriptor(string Name, string Description, JsonElement InputSchema);
