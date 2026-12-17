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
    /// <para>委派工具单独成一个注册表：子代理自身不应再拥有委派能力，
    /// 否则会出现无界的互相委派。</para>
    /// <para>委派工具是请求作用域对象：它们持有子代理注册表，
    /// 而注册表在委派时解析子代理工厂——子代理工厂要绑定本次请求的轨迹出口。</para>
    /// </remarks>
    public static IServiceCollection AddSubAgentTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<SubAgentTool>();
        services.TryAddScoped<HandoffTool>();
        services.TryAddScoped<SubAgentToolRegistry>();

        // 委派工具是组合注册表的一个来源：与内置工具、技能工具并列，
        // 因此注册为来源端口而非对外的注册表端口。
        services.AddScoped<ISubToolRegistry>(provider => provider.GetRequiredService<SubAgentToolRegistry>());

        return services;
    }
}
