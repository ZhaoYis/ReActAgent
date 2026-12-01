using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;

namespace ReActAgent.Mcp;

/// <summary>
/// 按配置创建 MCP 客户端与注册表。
/// </summary>
public static class McpToolRegistryFactory
{
    /// <summary>
    /// 按配置创建并连接全部 MCP 服务器，返回聚合后的工具注册表。
    /// </summary>
    /// <param name="options">MCP 配置。</param>
    /// <param name="loggerFactory">可选的日志工厂。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的连接建立。</param>
    /// <returns>已完成工具发现的注册表。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public static Task<McpToolRegistry> CreateAsync(
        McpOptions options,
        ILoggerFactory? loggerFactory = null,
        CancellationToken ct = default) =>
        CreateAsync(options, new SdkMcpTransportFactory(), loggerFactory, ct);

    /// <summary>
    /// 按配置与指定的传输工厂创建并连接全部 MCP 服务器。
    /// </summary>
    /// <param name="options">MCP 配置。</param>
    /// <param name="transportFactory">传输通道工厂。</param>
    /// <param name="loggerFactory">可选的日志工厂。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的连接建立。</param>
    /// <returns>已完成工具发现的注册表。</returns>
    /// <exception cref="ArgumentNullException">必填参数为 <see langword="null"/> 时抛出。</exception>
    internal static async Task<McpToolRegistry> CreateAsync(
        McpOptions options,
        IMcpTransportFactory transportFactory,
        ILoggerFactory? loggerFactory = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(transportFactory);

        var logger = loggerFactory?.CreateLogger<McpClient>();
        var entries = new List<McpServerEntry>();

        foreach (var server in options.Servers)
        {
            if (string.IsNullOrWhiteSpace(server.Name))
            {
                logger?.LogWarning("MCP 服务器缺少名称，已跳过。");
                continue;
            }

            IClientTransport transport;

            try
            {
                transport = transportFactory.Create(server);
            }
            catch (McpException ex)
            {
                // 配置错误属于可预期问题：只告警并跳过该服务器，不中断整体装配。
                logger?.LogWarning(ex, "MCP 服务器 {Server} 的传输配置无效，已跳过。", server.Name);
                continue;
            }

            entries.Add(new McpServerEntry(new McpClient(transport, server.Name, logger, loggerFactory)));
        }

        var registry = new McpToolRegistry(entries, logger);
        await registry.InitializeAsync(ct).ConfigureAwait(false);

        return registry;
    }
}
