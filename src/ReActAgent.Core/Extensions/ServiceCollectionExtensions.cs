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

        services.TryAddSingleton<ITraceSink, NullTraceSink>();

        // 请求级轨迹出口：作用域内唯一，允许把只对本次请求有效的出口（如 SSE）挂上来。
        // 不得登记为 ITraceSinkContributor：全局出口由组合器汇聚，参与组合会与自身依赖成环。
        services.TryAddScoped<IRequestTraceSink, RequestScopeTraceSink>();

        // 灵魂来源：默认按配置装配（含可选的 SOUL.md 文件）。
        // 宿主可注册自己的实现替换它——TryAdd 保证宿主优先。
        services.TryAddSingleton<ISoulProvider, SoulProvider>();

        // 生命周期钩子默认不做任何事：宿主可自行注册实现来拦截工具调用或观察流程。
        services.TryAddSingleton<IAgentHooks, NoOpAgentHooks>();

        // 确认器默认一律拒绝：审批能力缺失时不应等于默认放行。
        services.TryAddSingleton<IConfirmationProvider, DenyByDefaultConfirmationProvider>();

        // 费用估算器：配置里的单价覆盖内置默认值，其余模型沿用内置表。
        services.TryAddSingleton<ICostEstimator, CostEstimator>();

        // 长时任务登记表：进程内实现，任务号不跨进程存活。
        services.TryAddSingleton<IJobRegistry, InMemoryJobRegistry>();

        // 会话级授权记录：复用会话元数据，不额外引入持久化机制。
        // 依赖请求作用域的会话存储，因此是请求作用域对象。
        services.TryAddScoped<IToolGrantStore, SessionMetadataGrantStore>();

        RegisterSessionStore(services);

        services.TryAddSingleton<ReActPromptBuilder>();

        services.TryAddSingleton<IPromptBuilder>(provider => provider.GetRequiredService<ReActPromptBuilder>());
        // 重试策略是请求作用域对象：重试事实写进本次请求的轨迹出口。
        services.TryAddScoped<IRetryPolicy, ExponentialBackoffRetryPolicy>();
        services.TryAddSingleton<ITerminationStrategy, DefaultTerminationStrategy>();
        // 基础推理策略：每个策略自述其推理模式，工厂据此挑选。
        // 新增一种推理方式只需实现 IReasoningStrategy 并在这里登记。
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IReasoningStrategy, NativeToolCallStrategy>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IReasoningStrategy, TextualReasoningStrategy>());
        services.TryAddSingleton<IReasoningStrategyFactory, ReasoningStrategyFactory>();
        // 工具调用判定器是请求作用域对象：它依赖会话级授权记录，后者也在请求作用域内。
        services.TryAddScoped<IToolCallGuard, ToolCallGuard>();
        // 工具执行器是请求作用域对象：它持有请求作用域的工具注册表。
        services.TryAddScoped<IToolExecutor, ToolExecutor>();

        // 配置驱动的默认护栏：未配置约束时实现自身放行，可以无条件注册。
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IInputGuardrail, KeywordInputGuardrail>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutputGuardrail, LengthLimitOutputGuardrail>());

        // 智能体是请求作用域对象：它绑定到本次请求的轨迹出口。
        services.TryAddScoped<IAgent, ReActAgent>();

        return services;
    }

    /// <summary>
    /// 注册可被委派的子代理集合。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="registrations">
    /// 子代理注册项的工厂：它在容器构建完成后才被调用，子代理可以依赖容器里的资源。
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

        // 子代理注册表是请求作用域对象：注册项工厂在委派发生时才解析子代理工厂，
        // 子代理工厂绑定到本次请求的轨迹出口。
        services.AddScoped<ISubAgentRegistry>(provider => new SubAgentRegistry(registrations(provider)));

        return services;
    }

    /// <summary>
    /// 注册会话存储：候选实现按存储方式登记，由工厂按配置挑选。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <remarks>
    /// <para>候选实现由容器提供（各自声明存储方式），工厂按配置挑选；
    /// 注册 lambda 只负责"选哪一个"，不构造任何实例。</para>
    /// <para>候选实现以具体类型登记、按需交给工厂：若它们也以
    /// <see cref="ISessionStore"/> 登记，工厂枚举候选时会把"生效的存储"本身
    /// 一并枚举进去，而生效的存储又依赖工厂——形成循环依赖。</para>
    /// </remarks>
    private static void RegisterSessionStore(IServiceCollection services)
    {
        services.TryAddSingleton<InMemorySessionStore>();
        services.TryAddSingleton<FileSystemSessionStore>();

        // 工厂是请求作用域对象：它按请求创建"生效的存储"，并把该请求的轨迹出口交给摘要装饰器。
        services.TryAddScoped<ISessionStoreFactory>(provider => new SessionStoreFactory(
            [
                provider.GetRequiredService<InMemorySessionStore>(),
                provider.GetRequiredService<FileSystemSessionStore>(),
            ],
            provider.GetRequiredService<IOptions<SessionOptions>>(),
            provider.GetService<IChatModel>(),
            provider.GetService<ITraceSink>(),
            provider.GetService<ILogger<SummarizingSessionStore>>(),
            provider.GetService<IRequestTraceSink>()));

        // 生效的会话存储是请求作用域对象：底层存储仍是单例（会话内容跨请求保留），
        // 作用域内只多一层装饰器实例。
        services.TryAddScoped<ISessionStore>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<SessionOptions>>().Value;

            return provider.GetRequiredService<ISessionStoreFactory>().Create(options.Storage);
        });
    }
}
