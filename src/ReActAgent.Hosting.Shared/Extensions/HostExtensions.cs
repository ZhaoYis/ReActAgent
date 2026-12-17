using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Extensions;
using ReActAgent.Mcp;

namespace ReActAgent.Hosting.Shared.Extensions;

/// <summary>
/// 提供宿主共用的能力装配入口。
/// </summary>
public static class HostExtensions
{
    /// <summary>
    /// 异步建立 MCP 工具来源并装配宿主共用的全部能力。
    /// </summary>
    /// <param name="services">待装配的服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="loggerFactory">MCP 连接使用的日志工厂。</param>
    /// <param name="options">宿主差异点；为 <see langword="null"/> 时全部取默认值。</param>
    /// <param name="ct">用于取消 MCP 连接与工具发现的令牌。</param>
    /// <returns>已建立并由调用方负责异步释放的 MCP 工具注册表；未启用或未发现工具时为 <see langword="null"/>。</returns>
    /// <exception cref="ArgumentNullException">必填参数为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="OperationCanceledException">MCP 建立或工具发现期间收到取消请求时抛出。</exception>
    public static async Task<McpToolRegistry?> AddReActHostServicesAsync(
        this IServiceCollection services,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        HostServiceOptions? options = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        // 内置与技能工具先注册：组合注册表按注册顺序收集来源，
        // 内置工具必须排在 MCP 工具之前，同名时以优先级高者为准。
        services.AddReActHostServices(configuration, options);

        // MCP 最后注册：连接建立与工具发现都可能失败，
        // 放在后面可以让失败发生在其余能力装配完成之后。
        return await services
            .AddMcpToolRegistryAsync(configuration, loggerFactory, ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 按配置装配宿主共用的全部能力。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">宿主差异点；为 <see langword="null"/> 时全部取默认值。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    internal static IServiceCollection AddReActHostServices(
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

        // 提示词构建器与轨迹出口先于引擎装配登记：这两个端口按“先注册者胜出”解析，
        // 先登记才能盖住引擎装配处的默认实现（不带技能清单的构建器、空轨迹出口）；
        // 宿主若已自行注册了同名端口，这里同样自动让位。
        services.AddSkillAwarePromptBuilder();

        services.AddTraceSink(configuration, options);

        services.AddReActAgent(agent =>
        {
            configuration.GetSection(AgentOptions.SectionName).Bind(agent);
            options.ConfigureAgentOptions?.Invoke(agent);
        });

        return services;
    }
}
