using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Cli;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Sessions;
using ReActAgent.Hosting.Shared;
using ReActAgent.Hosting.Shared.Extensions;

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

        using var bootstrapLoggerFactory = LoggerFactory.Create(builder => builder.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.TimestampFormat = "HH:mm:ss ";
        }));

        var services = new ServiceCollection();

        services.AddSingleton<IConfiguration>(configuration);

        // 控制台渲染器由容器构造：轨迹输出与时间轴渲染共用同一个实例。
        services.AddSingleton<ConsoleRenderer>();
        services.AddSingleton<ITraceSinkContributor>(provider => provider.GetRequiredService<ConsoleRenderer>());

        services.AddLogging(builder => builder.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.TimestampFormat = "HH:mm:ss ";
        }));

        // 人工确认器：宿主自己注册进容器，共用装配里的默认实现不会覆盖它。
        AddConsoleConfirmationProvider(services, configuration);

        // MCP 建立、工具发现与其余服务装配共用一个异步入口。
        await using var mcpRegistry = await services
            .AddReActHostServicesAsync(
                configuration,
                bootstrapLoggerFactory,
                BuildHostServiceOptions(cli))
            .ConfigureAwait(false);

        await using var provider = services.BuildServiceProvider();

        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("ReActAgent.Cli");
        var renderer = provider.GetRequiredService<ConsoleRenderer>();

        // 轨迹配置从容器取单一来源：手工再绑一份会与容器里的那份产生分叉。
        var tracingOptions = provider.GetRequiredService<IOptions<TracingOptions>>().Value;

        // 智能体、工具注册表与子代理注册表都是请求作用域对象：显式开一个长生命周期作用域，
        // 避免在根容器上解析作用域服务，也保证它们来自同一作用域。
        using var scope = provider.CreateScope();
        var scopedServices = scope.ServiceProvider;

        var toolRegistry = scopedServices.GetRequiredService<IToolRegistry>();
        var subAgents = scopedServices.GetService<ISubAgentRegistry>();
        var sessionStore = scopedServices.GetRequiredService<ISessionStore>();
        var grants = scopedServices.GetRequiredService<IToolGrantStore>();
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

        // 智能体注册为请求作用域：与工具、子代理注册表取自同一作用域。
        var agent = scopedServices.GetRequiredService<IAgent>();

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
    /// <param name="cli">命令行参数。</param>
    /// <returns>演示宿主覆盖的配置。</returns>
    private static HostServiceOptions BuildHostServiceOptions(CommandLineOptions cli)
    {
        // 能力装配由共用库统一完成：模型、工具来源、记忆、护栏、轨迹与配置段绑定。
        // 演示宿主只提供自己的差异点——命令行覆盖。
        // 控制台轨迹与人工确认由宿主自己注册进容器：实例一律由容器构造。
        return new HostServiceOptions
        {
            ConfigureAgentOptions = options =>
            {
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
            },
            ConfigureOpenAiOptions = options =>
            {
                if (!string.IsNullOrWhiteSpace(cli.Model))
                {
                    options.Model = cli.Model;
                }

                if (!string.IsNullOrWhiteSpace(cli.BaseUrl))
                {
                    options.BaseUrl = cli.BaseUrl;
                }
            },
        };
    }

    /// <summary>
    /// 按运行环境决定是否注册控制台人工确认器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <remarks>
    /// 人工确认：只有在交互式终端里才注册控制台确认器。
    /// 输入被重定向（管道、CI）时读 stdin 会立刻返回空内容，判定结果不可预期，
    /// 因此这种情况下继续沿用默认的"一律拒绝"实现。
    /// </remarks>
    private static void AddConsoleConfirmationProvider(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var approvalOptions = new ToolApprovalOptions();
        configuration.GetSection(ToolApprovalOptions.SectionName).Bind(approvalOptions);

        if (!approvalOptions.RequireApproval)
        {
            return;
        }

        if (Console.IsInputRedirected)
        {
            // 非交互环境下危险工具会被直接拒绝，必须提前说清楚，
            // 否则用户只会看到"工具未获确认"却不知道原因。
            Console.WriteLine("提示：已启用危险操作人工确认，但当前输入被重定向（非交互终端），");
            Console.WriteLine("      有副作用的工具调用会被直接拒绝。需要执行时请在交互式终端运行，");
            Console.WriteLine("      或在配置中设置 Approval:RequireApproval=false 关闭审批。");
            Console.WriteLine();

            return;
        }

        // 确认器由容器构造：宿主先注册，共用装配里的默认实现便不会覆盖它。
        services.AddSingleton<IConfirmationProvider, ConsoleConfirmationProvider>();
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
