namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Extensions;
using ReActAgent.Mcp;
using ReActAgent.OpenAI;

/// <summary>
/// 提供宿主共用的能力装配入口。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>本类型只负责"能力怎么装进容器"，
/// 不负责进程入口、日志呈现与端点定义。</para>
/// <para><b>顺序约定：</b>覆盖型注册（工具注册表、提示词构建器、模型客户端）
/// 一律用 <c>Replace</c>，保证容器里只留一个实现。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
public static class HostExtensions
{
    /// <summary>
    /// 按配置装配宿主共用的全部能力。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">宿主差异点；为 <see langword="null"/> 时全部取默认值。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public static IServiceCollection AddReActHostServices(
        this IServiceCollection services,
        IConfiguration configuration,
        HostServiceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        options ??= new HostServiceOptions();

        // 配置段绑定先于其它装配：选项类型一旦被解析，
        // 后续注册读取到的就是配置里的值。
        services.AddConfigurationSections(configuration);

        services.AddOpenAiModelClient(configuration, options);
        services.AddAgentTools(configuration, options);
        services.AddSubAgentRegistry(configuration, options);

        services.AddReActAgent(agent =>
        {
            configuration.GetSection(AgentOptions.SectionName).Bind(agent);
            options.ConfigureAgentOptions?.Invoke(agent);
        });

        // 提示词构建器在 AddReActAgent 之后替换：那里注册的是不带技能清单的默认实现。
        services.AddSkillAwarePromptBuilder();

        services.AddTraceSink(configuration, options);

        // 人工确认器在 AddReActAgent 之后替换：那里注册的是"一律拒绝"的默认实现。
        if (options.ConfirmationProvider is not null)
        {
            services.Replace(ServiceDescriptor.Singleton<IConfirmationProvider>(options.ConfirmationProvider));
        }

        return services;
    }
}
