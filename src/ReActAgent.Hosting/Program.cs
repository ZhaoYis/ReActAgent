using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Soul;
using ReActAgent.HttpApi.Extensions;
using ReActAgent.HttpApi.Swagger;
using ReActAgent.Mcp;
using ReActAgent.OpenAI;
using ReActAgent.OpenAI.Extensions;
using ReActAgent.Tools;
using ReActAgent.Tools.Extensions;
using ReActAgent.Tools.Options;
using ReActAgent.Tools.Skills;

// 会话配置类型与 ASP.NET Core 的同名类型冲突，此处用别名区分。
using SessionOptions = ReActAgent.Core.Sessions.SessionOptions;

namespace ReActAgent.Hosting;

/// <summary>
/// 服务化宿主的进程入口。
/// </summary>
/// <remarks>
/// 只负责装配与启动：HTTP 接口定义在 <c>ReActAgent.HttpApi</c>，
/// 真正的能力都在库层，宿主可按自己的需要替换控制器或改用其它部署形态。
/// </remarks>
internal static class Program
{
    /// <summary>
    /// 程序入口。
    /// </summary>
    /// <param name="args">命令行参数；当前仅支持 <c>--urls</c>。</param>
    /// <returns>进程退出码。</returns>
    private static async Task<int> Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,

            // 内容根固定为程序目录：配置文件随构建复制到该目录。
            // 不这样做的话，内容根会落在启动时的当前工作目录——
            // 从仓库根执行 dotnet run --project 时，配置文件根本读不到。
            ContentRootPath = AppContext.BaseDirectory,

            // 环境名由宿主显式解析：默认行为与演示宿主保持一致，
            // 否则同一份配置在两个宿主下的加载结果会不同。
            EnvironmentName = ResolveEnvironment(),
        });

        builder.Configuration.AddEnvironmentVariables();

        // MCP 配置只绑定一次：工具发现与容器装配共用同一份配置。
        var mcpOptions = new McpOptions();
        builder.Configuration.GetSection(McpOptions.SectionName).Bind(mcpOptions);

        // MCP 的工具发现必须先建立连接，而容器解析是同步的：
        // 注册表只能在容器构建之前建好。
        using var bootstrapLoggerFactory = LoggerFactory.Create(logging =>
        {
            logging.AddConfiguration(builder.Configuration.GetSection("Logging"));
            logging.AddSimpleConsole(options =>
            {
                options.SingleLine = true;
                options.TimestampFormat = "HH:mm:ss ";
            });
        });

        await using var mcpRegistry = await CreateMcpRegistryAsync(mcpOptions, bootstrapLoggerFactory).ConfigureAwait(false);

        AddHostServices(builder.Services, builder.Configuration, mcpRegistry);

        await using var app = builder.Build();

        LogApprovalNotice(app.Services);

        app.UseReActSwaggerUi();
        app.MapReActHttpApi();

        await app.RunAsync().ConfigureAwait(false);

        return 0;
    }

    /// <summary>
    /// 装配宿主所需的全部服务。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="mcpRegistry">MCP 工具注册表；未启用 MCP 时为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 装配顺序有讲究：模型客户端要排在 <c>AddOpenAiChatModel</c> 之后，
    /// 工具注册表要覆盖 <c>AddBuiltInTools</c> 注册的内置实现——
    /// 同类型多次注册时最后一次生效，顺序反了就会被前面的实现盖住。
    /// </remarks>
    internal static void AddHostServices(
        IServiceCollection services,
        IConfiguration configuration,
        McpToolRegistry? mcpRegistry)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOpenAiChatModel(options => BindOpenAiOptions(configuration, options));

        // 故障转移：主模型不可用时按顺序切换到备用模型。
        // 放在 AddOpenAiChatModel 之后——同类型多次注册时，最后一次生效。
        services.AddSingleton<IChatModel>(provider =>
        {
            var models = OpenAiModelClientFactory.CreateModels(
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<IOptions<OpenAiOptions>>().Value,
                provider.GetRequiredService<ILoggerFactory>());

            if (models.Count == 1)
            {
                return models[0];
            }

            return new FallbackChatModel(models, provider.GetService<ILogger<FallbackChatModel>>());
        });

        services.AddBuiltInTools(options =>
            configuration.GetSection(ToolOptions.SectionName).Bind(options));

        services.AddSkills(options =>
            configuration.GetSection(SkillOptions.SectionName).Bind(options));

        // 工具来源合并：内置工具 → 技能工具 → MCP 工具。
        // 前者优先，因此内置工具不会被同名工具覆盖。
        // 必须覆盖 AddBuiltInTools 注册的实现：那个实现只含内置工具。
        services.Replace(ServiceDescriptor.Singleton<IToolRegistry>(provider =>
        {
            var registries = new List<IToolRegistry>
            {
                provider.GetRequiredService<ToolRegistry>(),
                provider.GetRequiredService<SkillToolRegistry>(),
            };

            if (mcpRegistry is not null)
            {
                registries.Add(mcpRegistry);
            }

            return new CompositeToolRegistry(registries);
        }));

        // 轨迹输出：服务宿主没有控制台渲染器，轨迹写入 JSONL 文件；
        // 未配置路径时不产生文件输出。HTTP 接口的逐请求轨迹由 SSE 通道承担。
        services.AddSingleton<ITraceSink>(provider =>
        {
            var tracing = provider.GetRequiredService<IOptions<TracingOptions>>().Value;

            if (string.IsNullOrWhiteSpace(tracing.JsonlPath))
            {
                return NullTraceSink.Instance;
            }

            return new JsonlTraceSink(tracing.JsonlPath, tracing);
        });

        services.AddReActAgent(options =>
            configuration.GetSection(AgentOptions.SectionName).Bind(options));

        // 其余配置段统一在这里绑定：注册了选项类型却没有绑定配置源，
        // 用户写进配置文件的值就会被静默忽略。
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

        services.AddReActHttpApi();
        services.AddReActSwagger();
    }

    /// <summary>
    /// 绑定 OpenAI 协议配置，并用环境变量覆盖连接三要素。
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
    /// <param name="options">已绑定好的 MCP 配置。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <returns>启用 MCP 且发现到工具时返回注册表，否则返回 <see langword="null"/>。</returns>
    internal static async Task<McpToolRegistry?> CreateMcpRegistryAsync(
        McpOptions options,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (!options.Enabled || options.Servers.Count == 0)
        {
            return null;
        }

        var registry = await McpToolRegistryFactory
            .CreateAsync(options, loggerFactory)
            .ConfigureAwait(false);

        return registry.Count > 0 ? registry : null;
    }

    /// <summary>
    /// 提示审批策略对工具调用的实际影响。
    /// </summary>
    /// <param name="services">服务容器。</param>
    /// <remarks>
    /// 服务宿主没有人工确认通道：配置里开着审批时，有副作用的工具会被直接拒绝，
    /// 未声明风险等级的工具（如 MCP 工具）也按有副作用处理。
    /// 这条提示必须显式给出，否则调用方只会看到"工具被拒绝"却不知道原因。
    /// </remarks>
    private static void LogApprovalNotice(IServiceProvider services)
    {
        var approval = services.GetRequiredService<IOptions<ToolApprovalOptions>>().Value;

        if (!approval.RequireApproval)
        {
            return;
        }

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("ReActAgent.Hosting");

        logger.LogWarning(
            "已启用危险操作人工确认，但服务宿主没有确认通道：有副作用的工具调用（含未声明风险等级的工具）会被直接拒绝。需要在无人值守下放行时，请把 Approval:RequireApproval 设为 false。");
    }

    /// <summary>
    /// 解析进程环境名。
    /// </summary>
    /// <returns>环境名；未显式指定时按构建类型回落。</returns>
    /// <remarks>
    /// 优先采用 ASP.NET Core 的取值顺序（<c>ASPNETCORE_ENVIRONMENT</c> 在前）。
    /// 未显式指定时，调试构建回落 Development 以加载不入库的开发机私有配置，
    /// 发布构建回落 Production，避免把开发机配置带到线上。
    /// </remarks>
    internal static string ResolveEnvironment()
    {
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");

        if (!string.IsNullOrWhiteSpace(environment))
        {
            return environment;
        }

#if DEBUG
        return "Development";
#else
        return "Production";
#endif
    }
}
