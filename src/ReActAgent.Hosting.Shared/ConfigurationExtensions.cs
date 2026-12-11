namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Soul;

/// <summary>
/// 提供配置段绑定的装配入口。
/// </summary>
/// <remarks>
/// <para><b>边界：</b>本类型只做"配置 → 选项"的映射，
/// 不决定各配置项的业务含义。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
internal static class ConfigurationExtensions
{
    /// <summary>
    /// 绑定全部由配置文件驱动的配置段。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public static IServiceCollection AddConfigurationSections(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<SessionOptions>(options =>
            configuration.GetSection(SessionOptions.SectionName).Bind(options));
        services.Configure<PricingOptions>(options =>
            configuration.GetSection(PricingOptions.SectionName).Bind(options));
        services.Configure<SoulOptions>(options =>
            configuration.GetSection(SoulOptions.SectionName).Bind(options));
        services.Configure<AgentHooksOptions>(options =>
            configuration.GetSection(AgentHooksOptions.SectionName).Bind(options));
        services.Configure<ToolApprovalOptions>(options =>
            configuration.GetSection(ToolApprovalOptions.SectionName).Bind(options));
        services.Configure<TracingOptions>(options =>
            configuration.GetSection(TracingOptions.SectionName).Bind(options));

        return services;
    }
}
