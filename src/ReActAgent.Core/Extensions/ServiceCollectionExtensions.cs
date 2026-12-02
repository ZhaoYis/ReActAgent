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
    /// <param name="configureSessions">用于配置 <see cref="SessionOptions"/> 的委托。</param>
    /// <param name="configureHooks">用于配置 <see cref="AgentHooksOptions"/> 的委托。</param>
    /// <param name="configureExecution">用于配置 <see cref="ToolExecutionOptions"/> 的委托；后注册的配置覆盖先注册的。</param>
    /// <param name="configurePricing">用于配置 <see cref="PricingOptions"/> 的委托。</param>
    /// <param name="configureApproval">用于配置 <see cref="ToolApprovalOptions"/> 的委托。</param>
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
        Action<AgentOptions>? configure = null,
        Action<SessionOptions>? configureSessions = null,
        Action<AgentHooksOptions>? configureHooks = null,
        Action<ToolExecutionOptions>? configureExecution = null,
        Action<PricingOptions>? configurePricing = null,
        Action<ToolApprovalOptions>? configureApproval = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<AgentOptions>()
            .Configure(options => configure?.Invoke(options));

        services.AddOptions<SessionOptions>()
            .Configure(options => configureSessions?.Invoke(options));

        services.AddOptions<ToolApprovalOptions>()
            .Configure(options => configureApproval?.Invoke(options));

        services.AddOptions<PricingOptions>()
            .Configure(options => configurePricing?.Invoke(options));

        services.AddOptions<AgentHooksOptions>()
            .Configure(options => configureHooks?.Invoke(options));

        services.AddOptions<ToolExecutionOptions>()
            .Configure<IOptions<AgentOptions>>((execution, agent) =>
            {
                execution.Timeout = agent.Value.ToolTimeout;
                execution.AllowParallel = agent.Value.ParallelToolCalls;
                execution.MaxOutputChars = agent.Value.MaxToolOutputChars;
            })
            .Configure(options => configureExecution?.Invoke(options));

        services.TryAddSingleton<ITraceSink>(NullTraceSink.Instance);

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

        services.TryAddSingleton<IAgent>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            var logger = provider.GetService<ILogger<ReActAgent>>();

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
                    provider.GetService<CostEstimator>()));
        });

        return services;
    }
}
