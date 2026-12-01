using Microsoft.Extensions.Logging;

namespace ReActAgent.Mcp;

/// <summary>
/// 抽象 MCP 客户端的创建方式。
/// </summary>
/// <remarks>
/// <para>职责边界：本接口只负责"服务器配置 → 客户端"，不负责连接与工具发现
/// （那是 <see cref="McpClient"/> 的职责）。</para>
/// <para>扩展点：宿主可以提供自己的实现来接管客户端的创建过程；
/// 默认实现基于官方 MCP SDK。</para>
/// </remarks>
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
    McpClient Create(McpServerOptions options, ILogger? logger = null, ILoggerFactory? loggerFactory = null);
}
