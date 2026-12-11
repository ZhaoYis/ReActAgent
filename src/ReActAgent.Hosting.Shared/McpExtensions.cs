namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ReActAgent.Mcp;

/// <summary>
/// 提供 MCP 工具来源的装配入口。
/// </summary>
/// <remarks>
/// <para><b>调用时机：</b>必须在容器构建之前调用：工具发现需要先建立连接，
/// 而容器解析是同步的。</para>
/// <para><b>生命周期：</b>注册表由调用方释放：它持有各服务器的客户端，
/// 不释放时 stdio 子进程与 HTTP 连接会残留。注册采用**实例注册**——
/// 容器不跟踪实例注册的单例，因此不会重复释放，也不会在同步释放容器时
/// 因"只实现 IAsyncDisposable"而抛异常。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
public static class McpExtensions
{
    /// <summary>
    /// 按配置建立 MCP 工具注册表并注册为单例。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <returns>启用 MCP 且发现到工具时返回注册表，否则返回 <see langword="null"/>。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public static async Task<McpToolRegistry?> AddMcpToolRegistryAsync(
        this IServiceCollection services,
        IConfiguration configuration,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(services);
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

        if (registry.Count == 0)
        {
            return null;
        }

        // 实例注册：注册表的释放责任归调用方（宿主），
        // 容器既不跟踪也不释放它。
        services.AddSingleton(registry);

        return registry;
    }
}
