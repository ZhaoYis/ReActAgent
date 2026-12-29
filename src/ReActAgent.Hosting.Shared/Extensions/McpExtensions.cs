using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Mcp;

namespace ReActAgent.Hosting.Shared.Extensions;

/// <summary>
/// 提供 MCP 工具来源的装配入口。
/// </summary>
internal static class McpExtensions
{
    /// <summary>
    /// 按配置建立 MCP 工具注册表并注册为单例。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <param name="ct">用于取消连接建立与工具发现的令牌。</param>
    /// <returns>启用 MCP 且发现到工具时返回注册表，否则返回 <see langword="null"/>。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    internal static async Task<McpToolRegistry?> AddMcpToolRegistryAsync(
        this IServiceCollection services,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        // 连接发生在容器建成之前，这里从配置段读出本次发现要用的值。
        // 同时登记 IOptions<McpOptions>，后续解析与其它配置段一致。
        var options = new McpOptions();
        configuration.GetSection(McpOptions.SectionName).Bind(options);
        services.Configure<McpOptions>(bound => configuration.GetSection(McpOptions.SectionName).Bind(bound));

        if (!options.Enabled || options.Servers.Count == 0)
        {
            return null;
        }

        var registry = await McpToolRegistryFactory
            .CreateAsync(options, loggerFactory, ct)
            .ConfigureAwait(false);

        if (registry.Count == 0)
        {
            await registry.DisposeAsync().ConfigureAwait(false);

            return null;
        }

        services.AddSingleton(registry);

        // MCP 工具作为组合注册表的一个来源登记。
        services.AddSingleton<ISubToolRegistry>(registry);

        return registry;
    }
}
