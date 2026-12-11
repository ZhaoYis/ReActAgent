namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReActAgent.Abstractions;
using ReActAgent.Mcp;
using ReActAgent.Tools;
using ReActAgent.Tools.Extensions;
using ReActAgent.Tools.Options;
using ReActAgent.Tools.Skills;

/// <summary>
/// 提供工具来源的装配入口。
/// </summary>
/// <remarks>
/// <para><b>合并顺序：</b>内置工具 → 技能工具 → MCP 工具 → 子代理委派工具。
/// 前者优先，因此内置工具不会被同名工具覆盖。</para>
/// <para><b>顺序约定：</b>工具注册表用 <c>Replace</c> 覆盖内置实现，
/// 保证容器里只留一个合并后的注册表。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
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

        services.AddBuiltInTools(tool =>
            configuration.GetSection(ToolOptions.SectionName).Bind(tool));

        services.AddSkills(skill =>
            configuration.GetSection(SkillOptions.SectionName).Bind(skill));

        services.Replace(ServiceDescriptor.Singleton<IToolRegistry>(provider =>
        {
            var registries = new List<IToolRegistry>
            {
                provider.GetRequiredService<ToolRegistry>(),
                provider.GetRequiredService<SkillToolRegistry>(),
            };

            var mcpRegistry = provider.GetService<McpToolRegistry>();

            if (mcpRegistry is not null)
            {
                registries.Add(mcpRegistry);
            }

            // 委派工具单独放在最后：它只在配置了子代理时存在，
            // 且不应出现在子代理自己的工具集合里。
            var subAgentTools = provider.GetService<SubAgentToolRegistry>();

            if (subAgentTools is not null)
            {
                registries.Add(subAgentTools);
            }

            return new CompositeToolRegistry(registries);
        }));

        return services;
    }
}
