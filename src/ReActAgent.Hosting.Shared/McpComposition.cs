namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ReActAgent.Mcp;

/// <summary>
/// 按配置建立 MCP 工具注册表。
/// </summary>
/// <remarks>
/// <para><b>边界：</b>本类型只负责"配置 → 已完成工具发现的注册表"，
/// 注册表的所有权归调用方——它持有各服务器的客户端，
/// 不释放时 stdio 子进程与 HTTP 连接会残留。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
internal static class McpComposition
{
    /// <summary>
    /// 按配置建立 MCP 工具注册表。
    /// </summary>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <returns>启用 MCP 且发现到工具时返回注册表，否则返回 <see langword="null"/>。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public static async Task<McpToolRegistry?> CreateAsync(
        IConfiguration configuration,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        // MCP 配置只绑定一次：工具发现与其它装配共用同一份配置。
        var options = new McpOptions();
        configuration.GetSection(McpOptions.SectionName).Bind(options);

        if (!options.Enabled || options.Servers.Count == 0)
        {
            return null;
        }

        var registry = await McpToolRegistryFactory
            .CreateAsync(options, loggerFactory)
            .ConfigureAwait(false);

        return registry.Count > 0 ? registry : null;
    }
}
