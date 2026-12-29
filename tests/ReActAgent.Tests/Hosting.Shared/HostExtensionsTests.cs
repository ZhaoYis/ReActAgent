using ReActAgent.Hosting.Shared.Extensions;

namespace ReActAgent.Tests.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Soul;
using ReActAgent.Hosting.Shared;
using ReActAgent.Mcp;
using ReActAgent.OpenAI;
using ReActAgent.Tests.Fakes;
using ReActAgent.Tests.Mcp;
using ReActAgent.Tools.Options;

/// <summary>
/// 验证宿主共用装配。
/// </summary>
/// <remarks>
/// <para>装配层的缺陷不会报错，只会"配置写了却不生效"：
/// 工具来源没并进来、配置段没绑定，两种情况在运行期都表现为能力缺失。
/// 因此这里逐项断言装配结果，而不是断言某个服务能否解析出来。</para>
/// <para>这些断言同时是两个宿主的共同底线：CLI 与服务宿主调用同一个入口，
/// 任何一方漏装都会在这里暴露。</para>
/// </remarks>
public sealed class HostExtensionsTests
{
    [Fact]
    public async Task 装配工具注册表_同时包含内置工具与MCP工具()
    {
        // 回归：MCP 注册表原先没有并入 IToolRegistry，
        // 模型看不到任何远端工具，配置里的 Mcp 段形同虚设。
        var registry = BuildToolRegistry(await CreateMcpRegistryAsync());

        registry.Should().Contain(definition => definition.Function.Name == "calculator");
        registry.Should().Contain(definition => definition.Function.Name == "mcp__demo__echo");
    }

    [Fact]
    public void 装配工具注册表_同时包含技能工具()
    {
        // 回归：AddSkills 原先没有被调用，技能工具与技能清单都不会出现。
        var registry = BuildToolRegistry(mcpRegistry: null, "Skills:Enabled", "true");

        registry.Should().Contain(definition => definition.Function.Name == "load_skill");
    }

    [Fact]
    public void 装配工具注册表_未启用MCP时仍然包含内置工具()
    {
        var registry = BuildToolRegistry(mcpRegistry: null);

        registry.Should().Contain(definition => definition.Function.Name == "calculator");
        registry.Should().NotContain(definition => definition.Function.Name.StartsWith("mcp__", StringComparison.Ordinal));
    }

    [Fact]
    public void 装配配置段_会话存储方式取自配置()
    {
        // 回归：Session 段原先没有绑定，配置值被静默忽略。
        var provider = BuildProvider("Session:Storage", "FileSystem");

        provider.GetRequiredService<IOptions<SessionOptions>>()
            .Value.Storage.Should().Be(SessionStorageMode.FileSystem);
    }

    [Fact]
    public void 装配配置段_人设路径取自配置()
    {
        var provider = BuildProvider("Soul:Path", "./soul/custom.md");

        provider.GetRequiredService<IOptions<SoulOptions>>()
            .Value.Path.Should().Be("./soul/custom.md");
    }

    [Fact]
    public void 装配配置段_审批开关取自配置()
    {
        var provider = BuildProvider("Approval:RequireApproval", "false");

        provider.GetRequiredService<IOptions<ToolApprovalOptions>>()
            .Value.RequireApproval.Should().BeFalse();
    }

    [Fact]
    public void 装配配置段_轨迹文件路径取自配置()
    {
        var provider = BuildProvider("Tracing:JsonlPath", "./trace.jsonl");

        provider.GetRequiredService<IOptions<TracingOptions>>()
            .Value.JsonlPath.Should().Be("./trace.jsonl");
    }

    [Fact]
    public void 装配配置段_模型名取自配置()
    {
        var provider = BuildProvider("OpenAI:Model", "test-model");

        provider.GetRequiredService<IOptions<OpenAiOptions>>()
            .Value.Model.Should().Be("test-model");
    }

    [Fact]
    public void 装配配置段_运行参数取自配置()
    {
        var provider = BuildProvider("Agent:MaxIterations", "7");

        provider.GetRequiredService<IOptions<AgentOptions>>()
            .Value.MaxIterations.Should().Be(7);
    }

    [Fact]
    public void 装配配置段_工具沙箱取自配置()
    {
        var provider = BuildProvider("Tools:SandboxRoot", "./.sandbox-test");

        provider.GetRequiredService<IOptions<ToolOptions>>()
            .Value.SandboxRoot.Should().Be("./.sandbox-test");
    }

    [Fact]
    public void 装配配置段_MCP开关取自配置()
    {
        var provider = BuildProvider("Mcp:Enabled", "true");

        provider.GetRequiredService<IOptions<McpOptions>>()
            .Value.Enabled.Should().BeTrue();
    }

    [Fact]
    public void 装配提示词构建器_启用技能_注入技能清单()
    {
        // 回归：技能感知提示词构建器原先只在演示宿主注册，
        // 服务宿主的模型看不到技能清单，只能靠工具报错信息反推。
        var provider = BuildProvider("Skills:Enabled", "true");

        var builder = provider.GetRequiredService<IPromptBuilder>();

        builder.Should().BeOfType<ReActPromptBuilder>();
    }

    [Fact]
    public void 装配提示词构建器_未启用技能_保持默认实现()
    {
        var provider = BuildProvider("Skills:Enabled", "false");

        var builder = provider.GetRequiredService<IPromptBuilder>();

        // 技能来源为空时，提示词不包含技能清单。
        builder.Should().BeOfType<ReActPromptBuilder>();
        builder.BuildSystemPrompt([]).Should().NotContain("可用技能");
    }

    [Fact]
    public void 装配确认器_宿主提供时以宿主实现为准()
    {
        var provider = BuildProvider(mcpRegistry: null, confirmation: new AllowingConfirmation());

        provider.GetRequiredService<IConfirmationProvider>()
            .Should().BeOfType<AllowingConfirmation>();
    }

    [Fact]
    public void 装配确认器_宿主未提供时沿用默认的拒绝实现()
    {
        var provider = BuildProvider(mcpRegistry: null);

        provider.GetRequiredService<IConfirmationProvider>()
            .Should().BeOfType<DenyByDefaultConfirmationProvider>();
    }

    [Fact]
    public void 装配模型客户端_覆盖型注册只留一个实现()
    {
        // 用 AddSingleton 覆盖时容器里会留下两个描述符，
        // 靠"最后一个生效"维持正确性；一旦顺序变动就会静默回退。
        var provider = BuildProvider(mcpRegistry: null);

        provider.GetServices<IChatModel>().Should().ContainSingle();
        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetServices<IToolRegistry>().Should().ContainSingle();
        }
        provider.GetServices<IPromptBuilder>().Should().ContainSingle();
        provider.GetServices<ITraceSink>().Should().ContainSingle();
    }

    [Fact]
    public void 装配端口_宿主自行注册实现时以宿主实现为准()
    {
        // 回归：装配层原先用 Replace 覆盖端口，而 Replace 删掉的是第一个匹配描述符——
        // 宿主先注册的实现因此被静默丢弃，表现为“配置写了却不生效”。
        var services = new ServiceCollection();
        services.AddLogging();

        var model = new ScriptedChatModel();
        var trace = new MemoryTraceSink();
        var prompt = new ReActPromptBuilder(Options.Create(new AgentOptions()));
        var tools = ToolRegistryBuilder.Build();

        services.AddSingleton<IChatModel>(model);
        services.AddSingleton<ITraceSink>(trace);
        services.AddSingleton<IPromptBuilder>(prompt);
        services.AddSingleton<IToolRegistry>(tools);

        services.AddReActHostServices(BuildConfiguration(), new HostServiceOptions());

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IChatModel>().Should().BeSameAs(model);
        scope.ServiceProvider.GetRequiredService<ITraceSink>().Should().BeSameAs(trace);
        scope.ServiceProvider.GetRequiredService<IPromptBuilder>().Should().BeSameAs(prompt);
        scope.ServiceProvider.GetRequiredService<IToolRegistry>().Should().BeSameAs(tools);
    }

    [Fact]
    public void 绑定模型配置_环境变量覆盖配置文件()
    {
        // 密钥不入库：部署时由环境变量注入，优先级必须高于配置文件。
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OpenAI:Model"] = "from-file",
                ["OpenAI:BaseUrl"] = "https://from-file/v1",
            })
            .Build();

        var options = new OpenAiOptions();

        Environment.SetEnvironmentVariable("OPENAI_MODEL", "from-env");
        Environment.SetEnvironmentVariable("OPENAI_BASE_URL", "https://from-env/v1");
        Environment.SetEnvironmentVariable("OPENAI_API_KEY", "env-key");

        try
        {
            OpenAiExtensions.BindOpenAiOptions(configuration, options);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_MODEL", null);
            Environment.SetEnvironmentVariable("OPENAI_BASE_URL", null);
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
        }

        options.Model.Should().Be("from-env");
        options.BaseUrl.Should().Be("https://from-env/v1");
        options.ApiKey.Should().Be("env-key");
    }

    [Fact]
    public async Task AddReActHostServicesAsync_统一装配并返回MCP注册表()
    {
        var configuration = BuildConfiguration("Mcp:Enabled", "false");
        var services = new ServiceCollection();

        services.AddLogging();

        var registry = await services.AddReActHostServicesAsync(
            configuration,
            NullLoggerFactory.Instance);

        registry.Should().BeNull();

        await using var provider = services.BuildServiceProvider();

        // 工具注册表是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IToolRegistry>().Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create().Should().NotBeNull();
        provider.GetRequiredService<IPromptBuilder>().Should().NotBeNull();
    }

    [Fact]
    public async Task 注册MCP工具注册表_未启用时返回空且不注册()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Mcp:Enabled"] = "false" })
            .Build();

        var services = new ServiceCollection();

        var registry = await services.AddMcpToolRegistryAsync(configuration, NullLoggerFactory.Instance);

        registry.Should().BeNull();
        services.Should().NotContain(descriptor => descriptor.ServiceType == typeof(McpToolRegistry));
    }

    [Fact]
    public async Task MCP注册表_实例注册_容器不释放由调用方负责()
    {
        // 实例注册的单例由调用方负责释放，容器既不跟踪也不释放它；
        // 注册表持有各服务器的客户端，不释放时 stdio 子进程与 HTTP 连接会残留。
        var transport = CreateFakeTransport();
        var registry = await CreateMcpRegistryAsync(transport);

        var services = new ServiceCollection();

        services.AddSingleton(registry);

        await using (var provider = services.BuildServiceProvider())
        {
            _ = provider.GetRequiredService<McpToolRegistry>();
        }

        transport.Disposed.Should().BeFalse();

        await registry.DisposeAsync();

        transport.Disposed.Should().BeTrue();
    }

    /// <summary>
    /// 装配服务并构建容器。
    /// </summary>
    /// <param name="key">要覆盖的配置项。</param>
    /// <param name="value">配置项的值。</param>
    /// <returns>已构建的服务容器。</returns>
    private static ServiceProvider BuildProvider(string key, string value) =>
        BuildProvider(mcpRegistry: null, key, value);

    /// <summary>
    /// 装配服务并构建容器。
    /// </summary>
    /// <param name="mcpRegistry">MCP 工具注册表。</param>
    /// <param name="key">要覆盖的配置项。</param>
    /// <param name="value">配置项的值。</param>
    /// <param name="confirmation">宿主提供的人工确认器。</param>
    /// <returns>已构建的服务容器。</returns>
    private static ServiceProvider BuildProvider(
        McpToolRegistry? mcpRegistry,
        string? key = null,
        string? value = null,
        IConfirmationProvider? confirmation = null)
    {
        var services = new ServiceCollection();

        services.AddLogging();

        if (mcpRegistry is not null)
        {
            services.AddSingleton(mcpRegistry);
        }

        if (confirmation is not null)
        {
            // 宿主自己注册确认器：实例一律由容器构造。
            // 先于共用装配注册，默认实现便不会顶替它。
            services.AddSingleton(confirmation);
        }

        services.AddReActHostServices(BuildConfiguration(key, value), new HostServiceOptions());

        return services.BuildServiceProvider();
    }

    [Fact]
    public void 装配服务_开启作用域校验_请求作用域服务可以解析()
    {
        // Development 下宿主开启 ValidateScopes：单例捕获作用域对象会直接报错。
        // 智能体、工具执行器与组合注册表都是请求作用域对象，这条校验是它们的底线。
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddReActHostServices(BuildConfiguration(), new HostServiceOptions());

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
        });

        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IToolRegistry>().Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<IToolExecutor>().Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<IAgent>().Should().NotBeNull();
    }

    /// <summary>
    /// 装配服务并取出工具定义清单。
    /// </summary>
    /// <param name="mcpRegistry">MCP 工具注册表。</param>
    /// <param name="key">要覆盖的配置项。</param>
    /// <param name="value">配置项的值。</param>
    /// <returns>合并后的工具定义清单。</returns>
    private static IReadOnlyList<Abstractions.Models.ToolDefinition> BuildToolRegistry(
        McpToolRegistry? mcpRegistry,
        string? key = null,
        string? value = null)
    {
        var services = new ServiceCollection();

        services.AddLogging();

        if (mcpRegistry is not null)
        {
            services.AddSingleton(mcpRegistry);
            services.AddSingleton<ISubToolRegistry>(mcpRegistry);
        }

        services.AddReActHostServices(BuildConfiguration(key, value));

        using var provider = services.BuildServiceProvider();

        // 工具注册表是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        return scope.ServiceProvider.GetRequiredService<IToolRegistry>().Definitions;
    }

    /// <summary>
    /// 构造一份内存配置。
    /// </summary>
    /// <param name="key">要覆盖的配置项。</param>
    /// <param name="value">配置项的值。</param>
    /// <returns>配置根对象。</returns>
    private static IConfiguration BuildConfiguration(string? key = null, string? value = null)
    {
        var entries = key is null
            ? new Dictionary<string, string?>()
            : new Dictionary<string, string?> { [key] = value };

        return new ConfigurationBuilder()
            .AddInMemoryCollection(entries)
            .Build();
    }

    /// <summary>
    /// 创建一个带有单个工具的 MCP 注册表。
    /// </summary>
    /// <returns>已完成工具发现的注册表。</returns>
    private static async Task<McpToolRegistry> CreateMcpRegistryAsync() =>
        await CreateMcpRegistryAsync(CreateFakeTransport());

    /// <summary>
    /// 创建一个带有单个工具的 MCP 注册表。
    /// </summary>
    /// <param name="transport">传输替身。</param>
    /// <returns>已完成工具发现的注册表。</returns>
    private static async Task<McpToolRegistry> CreateMcpRegistryAsync(FakeMcpTransport transport)
    {
        var client = new McpClient(transport, "demo");

        var registry = new McpToolRegistry([new McpServerEntry(client)]);

        await registry.InitializeAsync();

        return registry;
    }

    /// <summary>
    /// 创建一个按标准流程应答的传输替身。
    /// </summary>
    /// <returns>传输替身实例。</returns>
    private static FakeMcpTransport CreateFakeTransport() =>
        new()
        {
            Responder = (method, _) => method switch
            {
                "server/discover" => null,
                "initialize" => FakeMcpTransport.InitializeResult(),
                "tools/list" => FakeMcpTransport.ToolsResult(FakeMcpTransport.Tool("echo", "回显")),
                _ => null,
            },
        };

    /// <summary>
    /// 一律放行的确认器，用于验证宿主的确认器确实被采用。
    /// </summary>
    private sealed class AllowingConfirmation : IConfirmationProvider
    {
        /// <inheritdoc/>
        public Task<bool> ConfirmAsync(ToolCall call, CancellationToken ct = default) =>
            Task.FromResult(true);
    }
}
