using Microsoft.Extensions.Logging;
using ReActAgent.Mcp.Transports;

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
    public static async Task<McpToolRegistry> CreateAsync(
        McpOptions options,
        ILoggerFactory? loggerFactory = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var logger = loggerFactory?.CreateLogger<McpClient>();
        var entries = new List<McpServerEntry>();

        foreach (var server in options.Servers)
        {
            if (string.IsNullOrWhiteSpace(server.Name))
            {
                logger?.LogWarning("MCP 服务器缺少名称，已跳过。");
                continue;
            }

            var transport = CreateTransport(server);
            entries.Add(new McpServerEntry(new McpClient(transport, server.Name, logger)));
        }

        var registry = new McpToolRegistry(entries, logger);
        await registry.InitializeAsync(ct).ConfigureAwait(false);

        return registry;
    }

    private static IMcpTransport CreateTransport(McpServerOptions server) =>
        server.Transport.ToLowerInvariant() switch
        {
            "http" or "https" or "streamable-http" => new HttpMcpTransport(server),
            _ => new StdioMcpTransport(server),
        };
}
