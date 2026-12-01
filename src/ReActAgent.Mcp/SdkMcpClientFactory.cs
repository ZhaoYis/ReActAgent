using Microsoft.Extensions.Logging;

namespace ReActAgent.Mcp;

/// <summary>
/// 基于官方 MCP SDK 的客户端工厂。
/// </summary>
/// <remarks>
/// <para>SDK 类型只在本类型内部出现：对外暴露的是本项目的
/// <see cref="McpClient"/>，因此宿主不需要引用 SDK 程序集。</para>
/// <para>传输方式由 <see cref="SdkMcpTransportFactory"/> 决定：
/// stdio 启动子进程，HTTP 支持自动探测、SSE 回退、会话恢复、附加头与 OAuth。</para>
/// </remarks>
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
    public McpClient Create(McpServerOptions options, ILogger? logger = null, ILoggerFactory? loggerFactory = null)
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
