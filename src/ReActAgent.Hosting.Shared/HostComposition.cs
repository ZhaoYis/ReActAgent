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
/// <para><b>为什么要有这一层：</b>CLI 与服务宿主跑的是同一套 Agent 能力，
/// 装配却曾各写一份。两份会在新增配置项时各自漂移——
/// 漏绑一个配置段，用户写进配置文件的值就会被静默忽略。</para>
/// <para><b>职责边界：</b>本类型只负责"能力怎么装进容器"，
/// 不负责进程入口、日志呈现与端点定义——那三样永远属于宿主。</para>
/// <para><b>顺序约定：</b>覆盖型注册（工具注册表、提示词构建器、模型客户端）
/// 一律用 <c>Replace</c>，保证容器里只留一个实现。
/// 用 <c>TryAdd</c> 时先注册者胜，装配顺序一变就会静默回退到内置实现。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
public static class HostComposition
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
        HostCompositionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        options ??= new HostCompositionOptions();

        // 配置段绑定先于其它装配：选项类型一旦被解析，
        // 后续注册读取到的就是配置里的值。
        ConfigurationSectionBinder.BindAll(services, configuration);

        OpenAiComposition.Add(services, configuration, options);
        ToolComposition.Add(services, configuration, options);
        SubAgentComposition.Add(services, configuration, options);

        services.AddReActAgent(agent =>
        {
            configuration.GetSection(AgentOptions.SectionName).Bind(agent);
            options.ConfigureAgentOptions?.Invoke(agent);
        });

        // 提示词构建器在 AddReActAgent 之后替换：那里注册的是不带技能清单的默认实现。
        PromptComposition.Add(services);

        TraceComposition.Add(services, configuration, options);

        // 人工确认器在 AddReActAgent 之后替换：那里注册的是"一律拒绝"的默认实现。
        if (options.ConfirmationProvider is not null)
        {
            services.Replace(ServiceDescriptor.Singleton<IConfirmationProvider>(options.ConfirmationProvider));
        }

        return services;
    }

    /// <summary>
    /// 绑定模型连接配置，并用环境变量覆盖连接三要素。
    /// </summary>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">待绑定的协议配置。</param>
    /// <remarks>
    /// 环境变量优先于配置文件：密钥不入库，部署时由环境注入。
    /// </remarks>
    internal static void BindOpenAiOptions(IConfiguration configuration, OpenAiOptions options)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        configuration.GetSection(OpenAiOptions.SectionName).Bind(options);

        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var baseUrl = Environment.GetEnvironmentVariable("OPENAI_BASE_URL");
        var model = Environment.GetEnvironmentVariable("OPENAI_MODEL");

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            options.ApiKey = apiKey;
        }

        if (!string.IsNullOrWhiteSpace(baseUrl))
        {
            options.BaseUrl = baseUrl;
        }

        if (!string.IsNullOrWhiteSpace(model))
        {
            options.Model = model;
        }
    }

    /// <summary>
    /// 按配置建立 MCP 工具注册表。
    /// </summary>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <returns>启用 MCP 且发现到工具时返回注册表，否则返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 调用方必须持有返回的注册表并在退出时释放：
    /// 它持有各服务器的客户端，不释放时 stdio 子进程与 HTTP 连接会残留。
    /// </remarks>
    public static async Task<McpToolRegistry?> CreateMcpRegistryAsync(
        IConfiguration configuration,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        return await McpComposition
            .CreateAsync(configuration, loggerFactory)
            .ConfigureAwait(false);
    }
}
