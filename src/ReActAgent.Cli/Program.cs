using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Cli;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Soul;
using ReActAgent.Core.Termination;
using ReActAgent.Mcp;
using ReActAgent.OpenAI;
using ReActAgent.OpenAI.Extensions;
using ReActAgent.Tools;
using ReActAgent.Tools.Extensions;
using ReActAgent.Tools.Options;
using ReActAgent.Tools.Skills;

namespace ReActAgent.Cli;

/// <summary>
/// 演示宿主的入口。
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        var cli = CommandLineOptions.Parse(args);

        if (cli.ShowHelp)
        {
            CommandLineOptions.PrintHelp();
            return 0;
        }

        var configuration = BuildConfiguration();
        var renderer = new ConsoleRenderer();

        // MCP 配置只绑定一次：工具发现与依赖注入共用同一份配置。
        var mcpOptions = new McpOptions();
        configuration.GetSection(McpOptions.SectionName).Bind(mcpOptions);

        using var bootstrapLoggerFactory = LoggerFactory.Create(builder => builder.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.TimestampFormat = "HH:mm:ss ";
        }));

        // MCP 工具注册表必须在构建服务容器之前建立：
        // 工具发现需要建立连接，而容器解析是同步的。
        await using var mcpRegistry = await CreateMcpRegistryAsync(mcpOptions, bootstrapLoggerFactory).ConfigureAwait(false);

        var services = BuildServices(configuration, cli, renderer, mcpRegistry);

        await using var provider = services.BuildServiceProvider();
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("ReActAgent.Cli");

        // 轨迹配置从容器取单一来源：手工再绑一份会与容器里的那份产生分叉。
        var tracingOptions = provider.GetRequiredService<IOptions<TracingOptions>>().Value;

        var toolRegistry = provider.GetRequiredService<IToolRegistry>();
        var subAgents = provider.GetService<ISubAgentRegistry>();
        var sessionStore = provider.GetRequiredService<ISessionStore>();
        var grants = provider.GetRequiredService<IToolGrantStore>();
        var sessionOptions = provider.GetRequiredService<IOptions<SessionOptions>>().Value;

        // 内存存储的会话不跨进程：退出即丢失。默认配置下给出一次提示，
        // 免得用户以为"会话已经存下来了"。
        if (sessionOptions.Storage == SessionStorageMode.Memory && !cli.ListTools)
        {
            logger.LogInformation(
                "会话存储为内存模式：会话不跨进程保留，退出后历史丢失。需要跨进程续接请把 Session:Storage 改为 FileSystem。");
        }

        if (cli.ListTools)
        {
            PrintTools(toolRegistry);
            return 0;
        }

        var agent = provider.GetRequiredService<IAgent>();

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            logger.LogWarning("收到中断信号，正在优雅退出……");
            cts.Cancel();
        };

        try
        {
            return cli.Input is null
                ? await RunInteractiveAsync(agent, toolRegistry, renderer, sessionStore, grants, tracingOptions, subAgents, cli.SessionId, cts.Token).ConfigureAwait(false)
                : await RunSingleTurnAsync(agent, cli, renderer, tracingOptions, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // 用户主动中断（Ctrl+C）：与任务超时区分开，给出可区分的提示。
            Console.WriteLine();
            Console.WriteLine("已取消。");
            return 130;
        }
        catch (AgentTimeoutException ex)
        {
            // 任务超出时间预算：属于可预期的终止，不是用户中断。
            logger.LogWarning("任务超时：{Message}", ex.Message);
            Console.WriteLine();
            Console.WriteLine($"任务超时（{ex.Timeout}），已中止执行。");
            return 124;
        }
        catch (OperationCanceledException)
        {
            // 非用户触发的取消（例如上游连接被重置）同样按取消处理，但退出码不同。
            Console.WriteLine();
            Console.WriteLine("已取消。");
            return 130;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "执行失败。");
            Console.Error.WriteLine($"执行失败：{ex.Message}");
            return 1;
        }
    }

    /// <summary>
    /// 创建一个子代理实例。
    /// </summary>
    /// <param name="provider">服务提供者，用于取模型与工具来源。</param>
    /// <param name="config">子代理配置。</param>
    /// <param name="mcpRegistry">MCP 工具注册表；为 <see langword="null"/> 时不并入。</param>
    /// <returns>构造好的子代理。</returns>
    /// <remarks>
    /// 子代理的工具集合**不含委派与转交工具**：
    /// 两个代理互相委派会让成本无界，因此委派只允许一层。
    /// </remarks>
    private static IAgent CreateSubAgent(
        IServiceProvider provider,
        SubAgentConfig config,
        McpToolRegistry? mcpRegistry)
    {
        var model = provider.GetRequiredService<IChatModel>();
        var agentOptions = provider.GetRequiredService<IOptions<AgentOptions>>().Value;

        var toolRegistries = new List<IToolRegistry>
        {
            provider.GetRequiredService<ToolRegistry>(),
            provider.GetRequiredService<SkillToolRegistry>(),
        };

        if (mcpRegistry is not null)
        {
            toolRegistries.Add(mcpRegistry);
        }

        var tools = new CompositeToolRegistry(toolRegistries);

        var options = new AgentOptions
        {
            Mode = agentOptions.Mode,
            MaxIterations = agentOptions.MaxIterations,
            MaxModelRetries = agentOptions.MaxModelRetries,
            RetryBaseDelay = agentOptions.RetryBaseDelay,
            Temperature = agentOptions.Temperature,
            MaxTokens = agentOptions.MaxTokens,
            Stream = agentOptions.Stream,
            ParallelToolCalls = agentOptions.ParallelToolCalls,
            MaxConsecutiveErrors = agentOptions.MaxConsecutiveErrors,
            ToolTimeout = agentOptions.ToolTimeout,
            MaxToolOutputChars = agentOptions.MaxToolOutputChars,
            MaxContextChars = agentOptions.MaxContextChars,
            MaxContextTokens = agentOptions.MaxContextTokens,
            TaskTimeout = agentOptions.TaskTimeout,
            SystemPrompt = string.IsNullOrWhiteSpace(config.SystemPrompt)
                ? agentOptions.SystemPrompt
                : config.SystemPrompt,
        };

        var termination = new CompositeTerminationStrategy(
        [
            new FinalAnswerTerminationStrategy(),
            new MaxIterationsTerminationStrategy(options.MaxIterations),
            new ConsecutiveErrorTerminationStrategy(options.MaxConsecutiveErrors),
        ]);

        var executor = new ToolExecutor(
            tools,
            new ToolExecutionOptions
            {
                Timeout = options.ToolTimeout,
                AllowParallel = options.ParallelToolCalls,
                MaxOutputChars = options.MaxToolOutputChars,
            },
            collaborators: new ToolExecutionCollaborators(
                Confirmation: provider.GetService<IConfirmationProvider>()));

        return new ReActAgent.Core.ReActAgent(
            ReasoningStrategyFactory.Create(options.Mode, model, options),
            tools,
            termination,
            executor,
            new ReActPromptBuilder(options.Mode),
            new ExponentialBackoffRetryPolicy(options.MaxModelRetries, options.RetryBaseDelay),
            options);
    }

    /// <summary>
    /// 构建配置来源：配置文件加环境变量。
    /// </summary>
    /// <returns>配置根对象。</returns>
    /// <remarks>
    /// 配置加载顺序为 <c>appsettings.json</c> → <c>appsettings.{环境}.json</c> → 环境变量，
    /// 后者覆盖前者。开发环境配置文件含本机私有信息，已被 <c>.gitignore</c> 排除。
    /// </remarks>
    private static IConfigurationRoot BuildConfiguration()
    {
#if DEBUG
        // 调试构建默认使用 Development 环境，以自动加载不入库的开发机私有配置；
        // 发布构建默认使用 Production，避免把开发机配置带到线上。
        const string DefaultEnvironment = "Development";
#else
        const string DefaultEnvironment = "Production";
#endif

        var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? DefaultEnvironment;

        return new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddJsonFile($"appsettings.{environment}.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build();
    }

    /// <summary>
    /// 组装全部依赖。
    /// </summary>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="cli">命令行参数。</param>
    /// <param name="renderer">控制台轨迹渲染器。</param>
    /// <param name="mcpRegistry">MCP 工具注册表；未启用 MCP 时为 <see langword="null"/>。</param>
    private static IServiceCollection BuildServices(
        IConfiguration configuration,
        CommandLineOptions cli,
        ITraceSink renderer,
        McpToolRegistry? mcpRegistry)
    {
        var services = new ServiceCollection();

        services.AddSingleton<IConfiguration>(configuration);

        services.AddLogging(builder => builder.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.TimestampFormat = "HH:mm:ss ";
        }));

        services.AddOptions<TracingOptions>()
            .Configure(options => configuration.GetSection(TracingOptions.SectionName).Bind(options));

        // 轨迹输出在 AddReActAgent 之前注册，确保不会被空实现覆盖。
        // JSONL 写入器用工厂注册，容器才能在退出时关闭文件句柄。
        services.AddSingleton(sp =>
        {
            var tracing = sp.GetRequiredService<IOptions<TracingOptions>>().Value;
            return new JsonlTraceSink(
                tracing.JsonlPath
                    ?? throw new InvalidOperationException("未配置 Tracing:JsonlPath，无法创建 JSONL 轨迹写入器。"),
                tracing);
        });

        services.AddSingleton<ITraceSink>(sp =>
        {
            var tracing = sp.GetRequiredService<IOptions<TracingOptions>>().Value;
            var sinks = new List<ITraceSink>();

            if (tracing.Console)
            {
                sinks.Add(renderer);
            }

            if (!string.IsNullOrWhiteSpace(tracing.JsonlPath))
            {
                sinks.Add(sp.GetRequiredService<JsonlTraceSink>());
            }

            return new CompositeTraceSink(sinks);
        });

        services.AddOpenAiChatModel(options =>
        {
            var envKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            var envBaseUrl = Environment.GetEnvironmentVariable("OPENAI_BASE_URL");
            var envModel = Environment.GetEnvironmentVariable("OPENAI_MODEL");

            configuration.GetSection(OpenAiOptions.SectionName).Bind(options);

            if (!string.IsNullOrWhiteSpace(envKey))
            {
                options.ApiKey = envKey;
            }

            if (!string.IsNullOrWhiteSpace(envBaseUrl))
            {
                options.BaseUrl = envBaseUrl;
            }

            if (!string.IsNullOrWhiteSpace(envModel))
            {
                options.Model = envModel;
            }

            if (!string.IsNullOrWhiteSpace(cli.Model))
            {
                options.Model = cli.Model;
            }

            if (!string.IsNullOrWhiteSpace(cli.BaseUrl))
            {
                options.BaseUrl = cli.BaseUrl;
            }
        });

        services.AddBuiltInTools(options =>
        {
            configuration.GetSection(ToolOptions.SectionName).Bind(options);
        });

        // 故障转移：主模型不可用时按顺序切换到备用模型。
        // 放在 AddOpenAiChatModel 之后——同类型多次注册时，最后一次生效。
        services.AddSingleton<IChatModel>(provider =>
        {
            var factory = provider.GetRequiredService<IHttpClientFactory>();
            var options = provider.GetRequiredService<IOptions<OpenAiOptions>>().Value;
            var logger = provider.GetRequiredService<ILogger<OpenAiChatModel>>();

            var models = new List<IChatModel>
            {
                new OpenAiChatModel(factory.CreateClient(OpenAiChatModel.HttpClientName), options, logger),
            };

            foreach (var fallback in options.Fallbacks)
            {
                var fallbackOptions = new OpenAiOptions
                {
                    BaseUrl = fallback.BaseUrl,
                    ApiKey = string.IsNullOrWhiteSpace(fallback.ApiKey) ? options.ApiKey : fallback.ApiKey,
                    Model = fallback.Model,
                    TimeoutSeconds = options.TimeoutSeconds,
                    Temperature = options.Temperature,
                    MaxTokens = options.MaxTokens,
                    IncludeUsageInStream = options.IncludeUsageInStream,
                };

                foreach (var header in options.ExtraHeaders)
                {
                    fallbackOptions.ExtraHeaders[header.Key] = header.Value;
                }

                models.Add(new OpenAiChatModel(
                    factory.CreateClient(OpenAiChatModel.HttpClientName),
                    fallbackOptions,
                    logger));
            }

            if (models.Count == 1)
            {
                return models[0];
            }

            return new FallbackChatModel(models, provider.GetService<ILogger<FallbackChatModel>>());
        });

        services.AddSkills(options =>
        {
            configuration.GetSection(SkillOptions.SectionName).Bind(options);
        });

        // 子代理：配置里声明名称、职责与系统提示词；实例在首次被委派时才创建。
        var subAgentConfigs = configuration
            .GetSection(SubAgentOptions.SectionName)
            .Get<List<SubAgentConfig>>() ?? [];

        if (subAgentConfigs.Count > 0)
        {
            services.AddSubAgents(sp => subAgentConfigs
                .Where(c => !string.IsNullOrWhiteSpace(c.Name))
                .Select(c => new SubAgentRegistration(
                    c.Name,
                    c.Description ?? string.Empty,
                    provider => CreateSubAgent(provider, c, mcpRegistry)))
                .ToArray());

            services.AddSubAgentTools();
        }

        // 工具来源合并：内置工具 → 技能工具 → MCP 工具 → 子代理委派工具。
        // 前者优先，因此内置工具不会被同名工具覆盖。
        services.AddSingleton<IToolRegistry>(sp =>
        {
            var registries = new List<IToolRegistry>
            {
                sp.GetRequiredService<ToolRegistry>(),
                sp.GetRequiredService<SkillToolRegistry>(),
            };

            if (mcpRegistry is not null)
            {
                registries.Add(mcpRegistry);
            }

            // 委派工具单独放在最后：它只在配置了子代理时存在，
            // 且不应出现在子代理自己的工具集合里。
            var subAgentTools = sp.GetService<SubAgentToolRegistry>();

            if (subAgentTools is not null)
            {
                registries.Add(subAgentTools);
            }

            return new CompositeToolRegistry(registries);
        });

        services.AddReActAgent(
            options =>
            {
                configuration.GetSection(AgentOptions.SectionName).Bind(options);

                if (!string.IsNullOrWhiteSpace(cli.Mode))
                {
                    var mode = CommandLineOptions.ParseMode(cli.Mode);

                    if (mode is null)
                    {
                        throw new InvalidOperationException(
                            $"未知的推理模式 '{cli.Mode}'，可选值：native、textual、auto。");
                    }

                    options.Mode = mode.Value;
                }

                if (cli.NoStream.HasValue)
                {
                    options.Stream = !cli.NoStream.Value;
                }
            });

        // 其余配置段用 Configure<T> 传入：装配入口只保留一个委托，
        // 新增配置类型不必改公开签名。
        services.Configure<SessionOptions>(options => configuration.GetSection(SessionOptions.SectionName).Bind(options));
        services.Configure<PricingOptions>(options => configuration.GetSection(PricingOptions.SectionName).Bind(options));

        // 灵魂是系统级配置：整个宿主共享同一份人设，不随会话变化。
        services.Configure<SoulOptions>(options => configuration.GetSection(SoulOptions.SectionName).Bind(options));

        // 审批配置只绑定一次：提示判断与容器配置都读这一份，避免两处来源不一致。
        var approvalOptions = new ToolApprovalOptions();
        configuration.GetSection(ToolApprovalOptions.SectionName).Bind(approvalOptions);

        services.Configure<ToolApprovalOptions>(options =>
        {
            options.RequireApproval = approvalOptions.RequireApproval;
            options.ApprovalTimeout = approvalOptions.ApprovalTimeout;
        });

        // 人工确认：只有在交互式终端里才注册控制台确认器。
        // 输入被重定向（管道、CI）时读 stdin 会立刻返回空内容，判定结果不可预期，
        // 因此这种情况下继续沿用默认的"一律拒绝"实现。
        var approvalRequired = approvalOptions.RequireApproval;

        if (approvalRequired)
        {
            if (!Console.IsInputRedirected)
            {
                services.AddSingleton<IConfirmationProvider, ConsoleConfirmationProvider>();
            }
            else
            {
                // 非交互环境下危险工具会被直接拒绝，必须提前说清楚，
                // 否则用户只会看到"工具未获确认"却不知道原因。
                Console.WriteLine("提示：已启用危险操作人工确认，但当前输入被重定向（非交互终端），");
                Console.WriteLine("      有副作用的工具调用会被直接拒绝。需要执行时请在交互式终端运行，");
                Console.WriteLine("      或在配置中设置 Approval:RequireApproval=false 关闭审批。");
                Console.WriteLine();
            }
        }

        // 提示词构建器：启用技能时用装饰器追加技能清单，未启用时保持默认构建器。
        // 装饰器在这里显式构造内部构建器，避免自引用。
        services.Replace(ServiceDescriptor.Singleton<IPromptBuilder>(sp =>
        {
            var skillOptions = sp.GetRequiredService<IOptions<SkillOptions>>().Value;
            var inner = new ReActPromptBuilder(sp.GetRequiredService<IOptions<AgentOptions>>().Value.Mode);

            return skillOptions.Enabled
                ? new SkillAwarePromptBuilder(inner, sp.GetRequiredService<ISkillProvider>())
                : inner;
        }));

        return services;
    }

    /// <summary>
    /// 按配置建立 MCP 工具注册表。
    /// </summary>
    /// <param name="options">已绑定好的 MCP 配置。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <returns>启用 MCP 且发现到工具时返回注册表，否则返回 <see langword="null"/>。</returns>
    private static async Task<McpToolRegistry?> CreateMcpRegistryAsync(
        McpOptions options,
        ILoggerFactory loggerFactory)
    {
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
    /// 执行单次问答。
    /// </summary>
    /// <param name="agent">智能体。</param>
    /// <param name="cli">命令行参数。</param>
    /// <param name="renderer">控制台轨迹渲染器。</param>
    /// <param name="tracing">轨迹配置。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>进程退出码。</returns>
    private static async Task<int> RunSingleTurnAsync(
        IAgent agent,
        CommandLineOptions cli,
        ConsoleRenderer renderer,
        TracingOptions tracing,
        CancellationToken ct)
    {
        // 渲染器是进程内单例，必须先清掉上一次任务的残留状态。
        renderer.Reset();

        var result = string.IsNullOrWhiteSpace(cli.SessionId)
            ? await agent.RunAsync(cli.Input!, ct).ConfigureAwait(false)
            : await agent.ResumeAsync(cli.SessionId, cli.Input!, ct).ConfigureAwait(false);

        // 模型可能反问用户：把问题转交给用户，拿到回答后从挂起点续跑。
        result = await ResolveSuspensionAsync(agent, result, ct).ConfigureAwait(false);

        WriteTimeline(renderer, tracing);

        Console.WriteLine();
        Console.WriteLine("────────────");
        Console.WriteLine(result.Content);
        Console.WriteLine();
        Console.WriteLine($"迭代 {result.Iterations} 轮，token 用量 {result.Usage?.TotalTokens ?? 0}。");

        if (result.EstimatedCost is { } cost)
        {
            Console.WriteLine($"估算费用 {cost:F6} 美元。");
        }

        return 0;
    }

    /// <summary>
    /// 输出本次任务的轨迹时间轴。
    /// </summary>
    /// <param name="renderer">控制台渲染器，内含本次任务收集到的轨迹事件。</param>
    /// <param name="tracing">轨迹配置。</param>
    private static void WriteTimeline(ConsoleRenderer renderer, TracingOptions tracing)
    {
        if (!tracing.ShowTimeline)
        {
            return;
        }

        var segments = TrajectoryProjection.Project(renderer.Events);

        foreach (var line in ConsoleTimelineRenderer.Render(segments))
        {
            Console.WriteLine(line);
        }
    }

    /// <summary>
    /// 执行交互式问答。
    /// </summary>
    /// <param name="agent">智能体。</param>
    /// <param name="toolRegistry">可用工具注册表。</param>
    /// <param name="renderer">控制台轨迹渲染器。</param>
    /// <param name="sessionStore">会话存储，用于列举与删除会话。</param>
    /// <param name="grants">会话级工具授权记录。</param>
    /// <param name="tracing">轨迹配置。</param>
    /// <param name="subAgents">子代理注册表；用于解析转交目标。</param>
    /// <param name="initialSessionId">初始会话标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>进程退出码。</returns>
    private static async Task<int> RunInteractiveAsync(
        IAgent agent,
        IToolRegistry toolRegistry,
        ConsoleRenderer renderer,
        ISessionStore sessionStore,
        IToolGrantStore grants,
        TracingOptions tracing,
        ISubAgentRegistry? subAgents,
        string? initialSessionId,
        CancellationToken ct)
    {
        Console.WriteLine("ReAct Agent 交互模式");
        Console.WriteLine("  /exit      退出");
        Console.WriteLine("  /tools     列出可用工具");
        Console.WriteLine("  /sessions  列出全部会话");
        Console.WriteLine("  /session <标识> 切换或创建会话");
        Console.WriteLine("  /session delete <标识> 删除会话");
        Console.WriteLine("  /new       开启不带历史的新会话");
        Console.WriteLine("  /grant <工具名>   允许当前会话直接调用该工具（跳过重复确认）");
        Console.WriteLine("  /revoke <工具名>  撤销当前会话对该工具的授权");
        Console.WriteLine();

        var sessionId = initialSessionId;

        // 转交会切换当前对话的代理：子代理接手后，后续输入都发给它。
        var currentAgent = agent;

        while (!ct.IsCancellationRequested)
        {
            Console.Write(sessionId is null ? "> " : $"[{sessionId}] > ");
            var line = Console.ReadLine();

            if (line is null)
            {
                break;
            }

            line = line.Trim();

            if (line.Length == 0)
            {
                continue;
            }

            if (line is "/exit" or "/quit")
            {
                break;
            }

            if (line == "/tools")
            {
                PrintTools(toolRegistry);
                continue;
            }

            if (line == "/sessions")
            {
                await PrintSessionsAsync(sessionStore, ct).ConfigureAwait(false);
                continue;
            }

            if (line == "/new")
            {
                sessionId = null;
                Console.WriteLine("已切换到无历史的新会话。");
                continue;
            }

            if (line.StartsWith("/grant", StringComparison.Ordinal) || line.StartsWith("/revoke", StringComparison.Ordinal))
            {
                await HandleGrantCommandAsync(line, sessionId, grants, ct).ConfigureAwait(false);
                continue;
            }

            if (line.StartsWith("/session", StringComparison.Ordinal))
            {
                var argument = line["/session".Length..].Trim();

                // "/session delete <标识>"：删除会话并退出当前会话。
                if (argument.StartsWith("delete", StringComparison.OrdinalIgnoreCase))
                {
                    var target = argument["delete".Length..].Trim();

                    if (target.Length == 0)
                    {
                        Console.WriteLine("用法：/session delete <标识>");
                        continue;
                    }

                    var removed = await sessionStore.RemoveAsync(target, ct).ConfigureAwait(false);
                    Console.WriteLine(removed ? $"已删除会话：{target}" : $"会话不存在：{target}");

                    if (string.Equals(target, sessionId, StringComparison.Ordinal))
                    {
                        sessionId = null;
                        Console.WriteLine("已切换到无历史的新会话。");
                    }

                    continue;
                }

                sessionId = argument.Length == 0 ? null : argument;
                Console.WriteLine(sessionId is null ? "已切换到无历史的新会话。" : $"当前会话：{sessionId}");
                continue;
            }

            // 每一轮都是一次新任务：先清掉上一轮可能残留的渲染状态。
            renderer.Reset();

            var result = sessionId is null
                ? await currentAgent.RunAsync(line, ct).ConfigureAwait(false)
                : await currentAgent.ResumeAsync(sessionId, line, ct).ConfigureAwait(false);

            // 模型反问时：收集回答后从挂起点续跑，并把回答归入当前会话。
            result = await ResolveSuspensionAsync(currentAgent, result, ct).ConfigureAwait(false);

            if (result.HandoffTarget is { } handoffTarget)
            {
                var next = ResolveHandoffTarget(subAgents, handoffTarget);

                if (next is not null)
                {
                    currentAgent = next;
                    Console.WriteLine($"已转交给子代理：{handoffTarget}");
                }
            }

            if (result.State == AgentRunState.Suspended && result.SessionId is { } suspendedSession)
            {
                // 挂起需要会话才能续跑：切到该会话，下次输入即视为对问题的回答。
                sessionId = suspendedSession;
            }

            WriteTimeline(renderer, tracing);

            Console.WriteLine();
            Console.WriteLine("────────────");
            Console.WriteLine(result.Content);
            Console.WriteLine();
        }

        return 0;
    }

    /// <summary>
    /// 解析转交目标对应的代理。
    /// </summary>
    /// <param name="subAgents">子代理注册表；未配置子代理时为 <see langword="null"/>。</param>
    /// <param name="target">目标代理名称。</param>
    /// <returns>目标代理；无法解析时返回 <see langword="null"/> 并给出提示。</returns>
    private static IAgent? ResolveHandoffTarget(ISubAgentRegistry? subAgents, string target)
    {
        if (subAgents is null)
        {
            Console.WriteLine($"无法转交：当前未配置子代理（目标 '{target}'）。");
            return null;
        }

        try
        {
            return subAgents.Resolve(target);
        }
        catch (ToolNotFoundException)
        {
            Console.WriteLine($"无法转交：未找到子代理 '{target}'。");
            return null;
        }
    }

    /// <summary>
    /// 处理挂起状态：把问题转交给用户，拿到回答后从挂起点续跑。
    /// </summary>
    /// <param name="agent">智能体。</param>
    /// <param name="result">上一次执行的结果。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>续跑后的结果；未发生挂起时原样返回。</returns>
    /// <remarks>
    /// 挂起时会话里存在一条等待人工输入的工具调用，
    /// 用户的回答会作为该调用的工具结果回填，因此回答必须经
    /// <c>ResumeAsync</c> 传入，不能当作新一轮提问。
    /// </remarks>
    private static async Task<AgentResult> ResolveSuspensionAsync(
        IAgent agent,
        AgentResult result,
        CancellationToken ct)
    {
        var current = result;

        while (current.State == AgentRunState.Suspended)
        {
            if (current.SessionId is not { } sessionId)
            {
                Console.WriteLine();
                Console.WriteLine($"Agent 需要你的输入：{current.PendingQuestion}");
                Console.WriteLine("（本次执行未绑定会话，无法自动续跑；请改用 --session <标识> 重试。）");
                return current;
            }

            Console.WriteLine();
            Console.WriteLine($"Agent 需要你的输入：{current.PendingQuestion}");

            var answer = Console.ReadLine();

            if (answer is null)
            {
                Console.WriteLine("（输入已结束，任务保持挂起。）");
                return current;
            }

            current = await agent.ResumeAsync(sessionId, answer, ct).ConfigureAwait(false);
        }

        return current;
    }

    /// <summary>
    /// 处理授权与撤销授权命令。
    /// </summary>
    /// <param name="line">用户输入的命令行。</param>
    /// <param name="sessionId">当前会话标识。</param>
    /// <param name="grants">会话级工具授权记录。</param>
    /// <param name="ct">取消令牌。</param>
    private static async Task HandleGrantCommandAsync(
        string line,
        string? sessionId,
        IToolGrantStore grants,
        CancellationToken ct)
    {
        var isGrant = line.StartsWith("/grant", StringComparison.Ordinal);
        var argument = line[(isGrant ? "/grant".Length : "/revoke".Length)..].Trim();

        if (argument.Length == 0)
        {
            Console.WriteLine($"用法：{(isGrant ? "/grant" : "/revoke")} <工具名>");
            return;
        }

        if (sessionId is null)
        {
            Console.WriteLine("当前没有会话：请先执行 /session <标识> 切换或创建会话。");
            return;
        }

        if (isGrant)
        {
            await grants.GrantAsync(sessionId, argument, ct).ConfigureAwait(false);
            Console.WriteLine($"已授权当前会话直接调用：{argument}");
        }
        else
        {
            await grants.RevokeAsync(sessionId, argument, ct).ConfigureAwait(false);
            Console.WriteLine($"已撤销当前会话对 {argument} 的授权。");
        }
    }

    /// <summary>
    /// 打印当前全部会话。
    /// </summary>
    /// <param name="sessionStore">会话存储。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步打印操作的任务。</returns>
    private static async Task PrintSessionsAsync(ISessionStore sessionStore, CancellationToken ct)
    {
        var sessions = await sessionStore.ListSessionIdsAsync(ct).ConfigureAwait(false);

        if (sessions.Count == 0)
        {
            Console.WriteLine("当前没有会话。");
            return;
        }

        Console.WriteLine($"当前会话（{sessions.Count} 个）：");

        foreach (var id in sessions)
        {
            Console.WriteLine($"  {id}");
        }

        Console.WriteLine();
    }

    /// <summary>
    /// 打印可用工具清单。
    /// </summary>
    private static void PrintTools(IToolRegistry registry)
    {
        var definitions = registry.Definitions;

        Console.WriteLine($"可用工具（{definitions.Count} 个）：");

        foreach (var definition in definitions)
        {
            Console.WriteLine();
            Console.WriteLine($"  {definition.Function.Name}");
            Console.WriteLine($"    {definition.Function.Description}");
            Console.WriteLine($"    参数：{definition.Function.Parameters.GetRawText()}");
        }

        Console.WriteLine();
    }
}
