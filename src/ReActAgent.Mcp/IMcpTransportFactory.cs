using ModelContextProtocol.Client;

namespace ReActAgent.Mcp;

/// <summary>
/// 把 MCP 服务器配置映射为协议传输通道。
/// </summary>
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
