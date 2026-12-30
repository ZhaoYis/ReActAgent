using Microsoft.Extensions.Logging;

namespace ReActAgent.Mcp;

/// <summary>
/// 抽象 MCP 客户端的创建方式。
/// </summary>
public interface IMcpClientFactory
{
    /// <summary>
    /// 按配置创建 MCP 客户端。
    /// </summary>
    /// <param name="options">服务器配置。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <param name="loggerFactory">可选的日志工厂。</param>
    /// <returns>尚未连接的客户端实例。</returns>
    /// <exception cref="McpException">配置缺失或传输方式不受支持时抛出。</exception>
    McpClient Create(McpServerOptions options, ILogger<McpClient>? logger = null, ILoggerFactory? loggerFactory = null);
}
