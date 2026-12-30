using Microsoft.Extensions.Logging;

namespace ReActAgent.Mcp;

/// <summary>
/// 基于官方 MCP SDK 的客户端工厂。
/// </summary>
public sealed class SdkMcpClientFactory : IMcpClientFactory
{
    /// <summary>
    /// 按配置创建 MCP 客户端。
    /// </summary>
    /// <param name="options">服务器配置。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <param name="loggerFactory">可选的日志工厂。</param>
    /// <returns>尚未连接的客户端实例。</returns>
    /// <exception cref="McpException">配置缺失或传输方式不受支持时抛出。</exception>
    public McpClient Create(McpServerOptions options, ILogger<McpClient>? logger = null,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        var transport = new SdkMcpTransportFactory().Create(options);

        // 握手超时必须显式传入：SDK 默认 60 秒，
        // 不传就等于让配置里的 TimeoutSeconds 在握手阶段失效。
        return new McpClient(
            transport,
            options.Name,
            logger,
            loggerFactory,
            TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds)));
    }
}
