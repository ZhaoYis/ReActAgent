using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReActAgent.Abstractions;
using ReActAgent.Tools;
using ReActAgent.Tools.Extensions;
using ReActAgent.Tools.Options;
using ReActAgent.Tools.Skills;

namespace ReActAgent.Hosting.Shared.Extensions;

/// <summary>
/// 提供工具来源的装配入口。
/// </summary>
internal static class ToolExtensions
{
    /// <summary>
    /// 注册内置工具、技能工具与合并后的工具注册表。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">宿主差异点。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public static IServiceCollection AddAgentTools(
        this IServiceCollection services,
        IConfiguration configuration,
        HostServiceOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        // 组合注册表由容器构造：各来源在容器里注册，组合层不再手工拼装。
        // 组合层是请求作用域对象：与工具执行器、智能体同属一次请求，单例会把作用域对象捕获在根容器里。
        // 先于各来源登记：端口按“先注册者胜出”解析，
        // 宿主若自行注册了 IToolRegistry，这里自动让位。
        services.TryAddScoped<IToolRegistry, CompositeToolRegistry>();

        services.AddBuiltInTools(tool =>
            configuration.GetSection(ToolOptions.SectionName).Bind(tool));

        services.AddSkills(skill =>
            configuration.GetSection(SkillOptions.SectionName).Bind(skill));

        return services;
    }
}
