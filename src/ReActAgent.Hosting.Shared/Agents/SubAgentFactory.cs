using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Termination;
using ReActAgent.Tools;

namespace ReActAgent.Hosting.Shared.Agents;

/// <summary>
/// 按配置组装子代理的工厂。
/// </summary>
/// <remarks>
/// <para>子代理与主代理共用大部分协作者，差异只有三处：覆盖过的运行参数、
/// 不含委派工具的工具集合，以及不转发内容增量的轨迹输出目标。</para>
/// <para>协作者全部由容器注入：这里不持有服务提供者，
/// 也就不会出现"到用的时候才解析依赖"的隐式依赖。</para>
/// </remarks>
internal sealed class SubAgentFactory
{
    private readonly IReasoningStrategyFactory _strategies;
    private readonly ITerminationStrategy _termination;
    private readonly IRetryPolicy _retryPolicy;
    private readonly IPromptBuilder _promptBuilder;
    private readonly IOptions<AgentOptions> _options;
    private readonly IReadOnlyList<ISubToolRegistry> _toolSources;
    private readonly ITraceSink _trace;
    private readonly IToolCallGuard _guard;
    private readonly IOptions<ToolExecutionOptions> _executionOptions;
    private readonly ISessionStore? _sessions;
    private readonly IAgentHooks? _hooks;
    private readonly ICostEstimator? _costEstimator;
    private readonly ISoulProvider? _souls;
    private readonly IReadOnlyList<IInputGuardrail> _inputGuardrails;
    private readonly IReadOnlyList<IOutputGuardrail> _outputGuardrails;
    private readonly ILoggerFactory? _loggerFactory;
    private readonly IRequestTraceSink? _requestTrace;

    /// <summary>
    /// 使用容器中的协作者初始化工厂。
    /// </summary>
    /// <param name="strategies">推理策略工厂。</param>
    /// <param name="termination">终止策略。</param>
    /// <param name="retryPolicy">模型调用重试策略。</param>
    /// <param name="promptBuilder">系统提示词构建器。</param>
    /// <param name="options">主代理的运行参数；子代理在此基础上覆盖自己的部分。</param>
    /// <param name="toolSources">全部工具来源；子代理只取可共享的那些。</param>
    /// <param name="trace">轨迹输出目标；子代理在其外面套一层过滤。</param>
    /// <param name="guard">工具调用判定器。</param>
    /// <param name="executionOptions">工具执行参数。</param>
    /// <param name="sessions">可选的会话存储。</param>
    /// <param name="hooks">可选的生命周期钩子。</param>
    /// <param name="costEstimator">可选的费用估算器。</param>
    /// <param name="souls">可选的人设来源。</param>
    /// <param name="inputGuardrails">输入侧护栏。</param>
    /// <param name="outputGuardrails">输出侧护栏。</param>
    /// <param name="loggerFactory">可选的日志工厂。</param>
    /// <param name="requestTrace">
    /// 可选的请求级轨迹出口。子代理事件经它转发到全局轨迹与本次请求的出口（如 SSE）；
    /// 为 <see langword="null"/> 时只写全局轨迹。
    /// </param>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public SubAgentFactory(
        IReasoningStrategyFactory strategies,
        ITerminationStrategy termination,
        IRetryPolicy retryPolicy,
        IPromptBuilder promptBuilder,
        IOptions<AgentOptions> options,
        IEnumerable<ISubToolRegistry> toolSources,
        ITraceSink trace,
        IToolCallGuard guard,
        IOptions<ToolExecutionOptions> executionOptions,
        ISessionStore? sessions = null,
        IAgentHooks? hooks = null,
        ICostEstimator? costEstimator = null,
        ISoulProvider? souls = null,
        IEnumerable<IInputGuardrail>? inputGuardrails = null,
        IEnumerable<IOutputGuardrail>? outputGuardrails = null,
        ILoggerFactory? loggerFactory = null,
        IRequestTraceSink? requestTrace = null)
    {
        ArgumentNullException.ThrowIfNull(strategies);
        ArgumentNullException.ThrowIfNull(termination);
        ArgumentNullException.ThrowIfNull(retryPolicy);
        ArgumentNullException.ThrowIfNull(promptBuilder);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(toolSources);
        ArgumentNullException.ThrowIfNull(trace);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(executionOptions);

        _strategies = strategies;
        _termination = termination;
        _retryPolicy = retryPolicy;
        _promptBuilder = promptBuilder;
        _options = options;
        _toolSources = toolSources.Where(source => true).ToArray();
        _trace = trace;
        _guard = guard;
        _executionOptions = executionOptions;
        _sessions = sessions;
        _hooks = hooks;
        _costEstimator = costEstimator;
        _souls = souls;
        _inputGuardrails = inputGuardrails?.ToArray() ?? [];
        _outputGuardrails = outputGuardrails?.ToArray() ?? [];
        _loggerFactory = loggerFactory;
        _requestTrace = requestTrace;
    }

    /// <summary>
    /// 按配置创建一个子代理。
    /// </summary>
    /// <param name="config">子代理配置，提供名字、职责说明与系统提示词。</param>
    /// <returns>组装好的子代理。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <see langword="null"/> 时抛出。</exception>
    public IAgent Create(SubAgentOptions config)
    {
        ArgumentNullException.ThrowIfNull(config);

        // 子代理继承主 Agent 当前所有运行参数，仅单独覆盖系统提示词与名称。
        var options = _options.Value.Clone();

        if (!string.IsNullOrWhiteSpace(config.SystemPrompt))
        {
            options.SystemPrompt = config.SystemPrompt;
        }

        // 子代理的轨迹进入同一条流，记录上带子代理名以便区分归属。
        options.AgentName = config.Name;

        // 子代理只继承可共享的工具来源：委派与转交工具留在主代理，
        // 否则子代理之间可以互相委派，成本不再有上界。
        var sharedSources = _toolSources.Where(source => source is ISharedToolRegistry);
        var tools = new CompositeToolRegistry(sharedSources);

        // 子代理工具执行器使用与主 Agent 相同的判定器与执行参数，
        // 但绑定自己的工具集合。
        var executor = new ToolExecutor(
            tools,
            _executionOptions,
            _guard,
            _loggerFactory?.CreateLogger<ToolExecutor>());

        // 子代理的轨迹不转发内容增量：增量没有执行体标识，转发会与主代理的输出交错。
        // 轨迹目标优先取请求级出口：它自身会转发到全局轨迹，两条路径不会重复写入。
        var trace = new FilteringTraceSink(_requestTrace ?? _trace, includeContentDeltas: false);

        return new Core.ReActAgent(
            _strategies,
            tools,
            _termination,
            executor,
            _promptBuilder,
            _retryPolicy,
            Options.Create(options),
            trace,
            _sessions,
            _loggerFactory?.CreateLogger<Core.ReActAgent>(),
            _hooks,
            _costEstimator,
            _souls,
            _inputGuardrails,
            _outputGuardrails);
    }
}
