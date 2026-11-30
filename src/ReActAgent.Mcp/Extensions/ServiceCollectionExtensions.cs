using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Mcp;

namespace ReActAgent.Mcp.Extensions;

/// <summary>
/// 提供 MCP 客户端的依赖注入装配入口。
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// 注册 MCP 配置。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">用于配置 <see cref="McpOptions"/> 的委托。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    public static IServiceCollection AddMcp(
        this IServiceCollection services,
        Action<McpOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<McpOptions>()
            .Configure(options => configure?.Invoke(options));

        return services;
    }
}
