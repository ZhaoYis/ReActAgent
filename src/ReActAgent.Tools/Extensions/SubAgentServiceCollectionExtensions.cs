using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReActAgent.Abstractions;
using ReActAgent.Tools.BuiltIn;

namespace ReActAgent.Tools.Extensions;

/// <summary>
/// 提供子代理委派能力的装配入口。
/// </summary>
public static class SubAgentServiceCollectionExtensions
{
    /// <summary>
    /// 注册委派与转交工具。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// <para>注册后可通过 <see cref="SubAgentToolRegistry"/> 解析工具集合，
    /// 再由宿主把它并入主 Agent 的工具集合。</para>
    /// <para>之所以单独成一个注册表而不是直接塞进内置工具表：
    /// 子代理自身不应该再拥有委派能力，否则会出现无界的互相委派。</para>
    /// </remarks>
    public static IServiceCollection AddSubAgentTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<SubAgentToolRegistry>(provider =>
        {
            var registry = new SubAgentToolRegistry();
            var subAgents = provider.GetRequiredService<ISubAgentRegistry>();

            registry.Register(new SubAgentTool(subAgents));
            registry.Register(new HandoffTool(subAgents));

            return registry;
        });

        return services;
    }
}
