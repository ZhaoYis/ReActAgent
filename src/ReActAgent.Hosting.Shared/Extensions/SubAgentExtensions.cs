using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReActAgent.Abstractions;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Hosting.Shared.Agents;
using ReActAgent.Tools.Extensions;

namespace ReActAgent.Hosting.Shared.Extensions;

/// <summary>
/// 提供子代理的装配入口。
/// </summary>
internal static class SubAgentExtensions
{
    /// <summary>
    /// 按配置注册子代理集合与委派工具。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">宿主差异点。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public static IServiceCollection AddSubAgentRegistry(
        this IServiceCollection services,
        IConfiguration configuration,
        HostServiceOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        // 子代理工厂由容器构造：协作者在构造时注入，不在创建子代理时才解析。
        // 工厂是请求作用域对象：它要绑定本次请求的轨迹出口，子代理事件才能进入请求级出口。
        services.AddScoped<SubAgentFactory>();

        // 子代理：配置里声明名称、职责与系统提示词；实例在首次被委派时才创建。
        var configs = configuration
            .GetSection(SubAgentOptions.SectionName)
            .Get<List<SubAgentOptions>>() ?? [];

        if (configs.Count == 0)
        {
            return services;
        }

        services.AddSubAgents(provider => configs
            .Where(config => !string.IsNullOrWhiteSpace(config.Name))
            .Select(config => new SubAgentRegistration(
                config.Name,
                config.Description ?? string.Empty,
                () => provider.GetRequiredService<SubAgentFactory>().Create(config)))
            .ToArray());

        services.AddSubAgentTools();

        return services;
    }
}
