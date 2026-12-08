using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Soul;

namespace ReActAgent.Cli;

/// <summary>
/// 把配置源绑定到各配置段。
/// </summary>
/// <remarks>
/// <para><b>为什么单独成类：</b>配置段的数量会随能力增长，
/// 把绑定逻辑留在入口方法里会让入口越来越长，也没法单独测试。
/// 这里只放"与 CLI 行为无关"的段——纯绑定，不需要额外逻辑。</para>
/// <para><b>例外：</b>审批配置（<c>Approval</c>）不在这里，
/// 因为它要同时供"提示判断"与"容器配置"读取同一份值，
/// 绑定方式与其它段不同。</para>
/// </remarks>
internal static class CliConfiguration
{
    /// <summary>
    /// 绑定与 CLI 行为无关的配置段。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public static void BindPlainSections(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // 每个配置段都必须在某处绑定：注册了选项类型却没有绑定配置源，
        // 用户写进配置文件的值就会被静默忽略。
        services.Configure<SessionOptions>(options => configuration.GetSection(SessionOptions.SectionName).Bind(options));
        services.Configure<PricingOptions>(options => configuration.GetSection(PricingOptions.SectionName).Bind(options));
        services.Configure<SoulOptions>(options => configuration.GetSection(SoulOptions.SectionName).Bind(options));
        services.Configure<AgentHooksOptions>(options => configuration.GetSection(AgentHooksOptions.SectionName).Bind(options));
    }
}
