using ModelContextProtocol.Client;

namespace ReActAgent.Mcp;

/// <summary>
/// 把 MCP 服务器配置映射为协议传输通道。
/// </summary>
/// <remarks>
/// <para>职责边界：本接口只负责"配置 → 传输通道"的映射，
/// 不负责连接与协议交互（那是 <see cref="McpClient"/> 的职责）。</para>
/// <para>扩展点：新增传输方式只需实现本接口并在
/// <see cref="SdkMcpTransportFactory"/> 中登记，无需改动客户端与注册表。</para>
/// </remarks>
internal interface IMcpTransportFactory
{
    /// <summary>
    /// 按配置创建传输通道。
    /// </summary>
    /// <param name="options">服务器配置。</param>
    /// <returns>可用于建立连接的传输通道。</returns>
    /// <exception cref="McpException">配置缺失或传输方式不受支持时抛出。</exception>
    IClientTransport Create(McpServerOptions options);
}
