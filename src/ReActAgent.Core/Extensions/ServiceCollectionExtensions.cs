using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Soul;
using ReActAgent.Core.Termination;

namespace ReActAgent.Core.Extensions;

/// <summary>
/// 提供 ReAct 引擎的依赖注入装配入口。
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// 注册 ReAct 智能体及其协作者。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">用于配置 <see cref="AgentOptions"/> 的委托。</param>
    /// <para>其余选项类型（<see cref="SessionOptions"/>、<see cref="ToolApprovalOptions"/>、
    /// <see cref="PricingOptions"/>、<see cref="AgentHooksOptions"/>）由宿主用
    /// <c>services.Configure&lt;T&gt;(...)</c> 配置，注册顺序在后者生效。</para>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// <para>本方法只注册与具体模型协议无关的部分；
    /// 模型客户端需另行通过对应协议的扩展方法注册。</para>
    /// <para>会话存储以 <c>TryAdd</c> 方式注册：宿主若自行注册了
    /// <see cref="ISessionStore"/>，则优先使用宿主的实现。</para>
    /// <para>日志为可选依赖：未调用 <c>AddLogging</c> 时使用空日志实现，
    /// 不会让装配过程抛异常。</para>
    /// </remarks>
    public static IServiceCollection AddReActAgent(
        this IServiceCollection services,
        Action<AgentOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<AgentOptions>()
            .Configure(options => configure?.Invoke(options));

        // 其余选项类型不在这里收委托：每多一个配置类型就多一个公开参数，
        // 装配入口会持续膨胀。宿主改用 services.Configure<T>(...) 即可覆盖默认值。
        services.AddOptions<SessionOptions>();
        services.AddOptions<ToolApprovalOptions>();
        services.AddOptions<PricingOptions>();
        services.AddOptions<AgentHooksOptions>();
        services.AddOptions<SoulOptions>();

        services.AddOptions<ToolExecutionOptions>()
            .Configure<IOptions<AgentOptions>>((execution, agent) =>
            {
                execution.Timeout = agent.Value.ToolTimeout;
                execution.AllowParallel = agent.Value.ParallelToolCalls;
                execution.MaxOutputChars = agent.Value.MaxToolOutputChars;
            });

        services.TryAddSingleton<ITraceSink>(NullTraceSink.Instance);

        // 灵魂来源：默认按配置装配（含可选的 SOUL.md 文件）。
        // 宿主可注册自己的实现替换它——TryAdd 保证宿主优先。
        services.TryAddSingleton<ISoulProvider>(provider => new SoulProvider(
            provider.GetRequiredService<IOptions<SoulOptions>>().Value,
            provider.GetService<ILogger<SoulProvider>>()));

        // 生命周期钩子默认不做任何事：宿主可自行注册实现来拦截工具调用或观察流程。
        services.TryAddSingleton<IAgentHooks>(NoOpAgentHooks.Instance);

        // 确认器默认一律拒绝：审批能力缺失时不应等于默认放行。
        services.TryAddSingleton<IConfirmationProvider>(DenyByDefaultConfirmationProvider.Instance);

        // 费用估算器：配置里的单价覆盖内置默认值，其余模型沿用内置表。
        services.TryAddSingleton<CostEstimator>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<PricingOptions>>().Value;
            var prices = new Dictionary<string, ModelPrice>(StringComparer.OrdinalIgnoreCase);

            foreach (var (name, price) in new CostEstimator().Prices)
            {
                prices[name] = price;
            }

            foreach (var (name, price) in options.Prices)
            {
                prices[name] = price;
            }

            return new CostEstimator(prices);
        });

        // 长时任务登记表：进程内实现，任务号不跨进程存活。
        services.TryAddSingleton<IJobRegistry, InMemoryJobRegistry>();

        // 会话级授权记录：复用会话元数据，不额外引入持久化机制。
        services.TryAddSingleton<IToolGrantStore>(provider =>
            new SessionMetadataGrantStore(provider.GetRequiredService<ISessionStore>()));

        // 会话存储必须注册：否则 Agent 拿到的会是 null，会话记忆形同虚设。
        // 默认仍是内存存储：落盘是有副作用的行为，必须由配置显式开启。
        services.TryAddSingleton<ISessionStore>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<SessionOptions>>().Value;

            ISessionStore store = options.Storage == SessionStorageMode.FileSystem
                ? new FileSystemSessionStore(
                    options.StoragePath,
                    options.MaxSessionFileBytes,
                    options.TimeToLive,
                    options.MaxMessagesPerSession,
                    options.LockTimeout)
                : new InMemorySessionStore(
                    options.MaxSessions,
                    options.MaxMessagesPerSession,
                    options.TimeToLive);

            if (options.SummarizeAfterMessages > 0)
            {
                var model = provider.GetService<IChatModel>();

                if (model is null)
                {
                    // 没有模型客户端就没有摘要能力：保持原样的会话存储，
                    // 而不是让装配过程在解析阶段抛异常。
                    return store;
                }

                var logger = provider.GetService<ILogger<SummarizingSessionStore>>();

                store = new SummarizingSessionStore(
                    store,
                    new ModelMessageSummarizer(model, options.MaxSummaryChars),
                    options.SummarizeAfterMessages,
                    options.KeepRecentMessages,
                    options.KeepOriginalMessages,
                    provider.GetService<ITraceSink>(),
                    logger);
            }

            return store;
        });

        services.TryAddSingleton<IPromptBuilder>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            return new ReActPromptBuilder(options.Mode);
        });

        services.TryAddSingleton<IRetryPolicy>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            var logger = provider.GetService<ILogger<ExponentialBackoffRetryPolicy>>();
            var trace = provider.GetService<ITraceSink>();
            return new ExponentialBackoffRetryPolicy(
                options.MaxModelRetries,
                options.RetryBaseDelay,
                logger: logger,
                trace: trace);
        });

        services.TryAddSingleton<ITerminationStrategy>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            return new CompositeTerminationStrategy(
            [
                new FinalAnswerTerminationStrategy(),
                new MaxIterationsTerminationStrategy(options.MaxIterations),
                new ConsecutiveErrorTerminationStrategy(options.MaxConsecutiveErrors),
            ]);
        });

        services.TryAddSingleton<ToolExecutor>(provider =>
        {
            var registry = provider.GetRequiredService<IToolRegistry>();
            var options = provider.GetRequiredService<IOptions<ToolExecutionOptions>>().Value;
            var logger = provider.GetService<ILogger<ToolExecutor>>();
            var collaborators = new ToolExecutionCollaborators(
                provider.GetService<IAgentHooks>(),
                provider.GetRequiredService<IOptions<AgentHooksOptions>>().Value,
                provider.GetService<IConfirmationProvider>(),
                provider.GetService<IToolGrantStore>());

            var approvalOptions = provider.GetRequiredService<IOptions<ToolApprovalOptions>>().Value;

            return new ToolExecutor(registry, options, logger, collaborators, approvalOptions);
        });

        services.TryAddSingleton<IReasoningStrategy>(provider =>
        {
            var model = provider.GetRequiredService<IChatModel>();
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            var providerInfo = provider.GetService<IModelProvider>();
            var loggerFactory = provider.GetService<ILoggerFactory>();
            return ReasoningStrategyFactory.Create(options.Mode, model, options, providerInfo, loggerFactory);
        });

        // 护栏：默认不注册任何实现，宿主要拦截时自行注册 IInputGuardrail / IOutputGuardrail。
        // 配置里的关键词清单与输出长度上限在装配 Agent 时转成默认实现。
        services.TryAddSingleton<IAgent>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            var logger = provider.GetService<ILogger<ReActAgent>>();

            var inputGuardrails = provider.GetServices<IInputGuardrail>().ToArray();
            var outputGuardrails = provider.GetServices<IOutputGuardrail>().ToArray();

            // 配置驱动的默认护栏：只在配置给出了约束时才生效，
            // 避免空实现的代理对象在每次判定时都被调用。
            if (options.BlockedInputKeywords.Count > 0)
            {
                inputGuardrails = [.. inputGuardrails, new KeywordInputGuardrail(options.BlockedInputKeywords)];
            }

            if (options.MaxOutputChars > 0)
            {
                outputGuardrails = [.. outputGuardrails, new LengthLimitOutputGuardrail(options.MaxOutputChars)];
            }

            return new ReActAgent(
                provider.GetRequiredService<IReasoningStrategy>(),
                provider.GetRequiredService<IToolRegistry>(),
                provider.GetRequiredService<ITerminationStrategy>(),
                provider.GetRequiredService<ToolExecutor>(),
                provider.GetRequiredService<IPromptBuilder>(),
                provider.GetRequiredService<IRetryPolicy>(),
                options,
                provider.GetRequiredService<ITraceSink>(),
                provider.GetService<ISessionStore>(),
                logger,
                new AgentCollaborators(
                    provider.GetService<IAgentHooks>(),
                    provider.GetService<CostEstimator>(),
                    provider.GetService<ISoulProvider>(),
                    inputGuardrails,
                    outputGuardrails));
        });

        return services;
    }

    /// <summary>
    /// 注册基于 ADO.NET 通用接口的只读查询执行器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="connectionFactory">创建数据库连接的工厂。</param>
    /// <param name="maxRows">单次查询最多返回多少行。</param>
    /// <param name="timeout">查询超时时长。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// 仓库不绑定任何数据库驱动：宿主提供连接工厂即可接入任意数据库。
    /// 只读性由语句校验、只读事务与数据库侧的只读账号共同保证。
    /// </remarks>
    public static IServiceCollection AddAdoNetSqlQuery(
        this IServiceCollection services,
        Func<DbConnection> connectionFactory,
        int maxRows = 200,
        TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(connectionFactory);

        services.AddSingleton<ISqlQueryExecutor>(provider => new AdoNetSqlQueryExecutor(
            connectionFactory,
            maxRows,
            timeout,
            provider.GetService<ILogger<AdoNetSqlQueryExecutor>>()));

        return services;
    }

    /// <summary>
    /// 注册可被委派的子代理集合。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="registrations">
    /// 子代理注册项的工厂：它在容器构建完成后才被调用，
    /// 因此子代理可以依赖容器里的模型客户端等资源。
    /// </param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// 注册子代理后，宿主还需把委派与转交工具并入主 Agent 的工具集合
    /// （见 <c>ReActAgent.Tools</c> 的 <c>AddSubAgentTools</c>）。
    /// </remarks>
    public static IServiceCollection AddSubAgents(
        this IServiceCollection services,
        Func<IServiceProvider, IEnumerable<SubAgentRegistration>> registrations)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(registrations);

        services.AddSingleton<ISubAgentRegistry>(provider => new SubAgentRegistry(provider, registrations(provider)));

        return services;
    }
}
