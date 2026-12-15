using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Termination;

namespace ReActAgent.HttpApi.Agents;

/// <summary>
/// 使用容器中的协作者按请求创建 Agent 实例。
/// </summary>
/// <remarks>
/// 每次请求的轨迹输出目标不同（走 SSE 通道），因此不能直接复用容器里的单例 Agent；
/// 协作者本身是共享的，由容器注入。
/// </remarks>
public sealed class HttpApiAgentFactory : IAgentFactory
{
    private readonly IReasoningStrategyFactory _strategies;
    private readonly IToolRegistry _tools;
    private readonly ITerminationStrategy _termination;
    private readonly IToolExecutor _executor;
    private readonly IPromptBuilder _promptBuilder;
    private readonly IRetryPolicy _retryPolicy;
    private readonly IOptions<AgentOptions> _options;
    private readonly ISessionStore? _sessions;
    private readonly IAgentHooks? _hooks;
    private readonly ICostEstimator? _costEstimator;
    private readonly ISoulProvider? _souls;
    private readonly IReadOnlyList<IInputGuardrail> _inputGuardrails;
    private readonly IReadOnlyList<IOutputGuardrail> _outputGuardrails;
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// 使用容器中的协作者初始化工厂。
    /// </summary>
    /// <param name="strategies">推理策略工厂。</param>
    /// <param name="tools">工具注册表。</param>
    /// <param name="termination">终止策略。</param>
    /// <param name="executor">工具执行器。</param>
    /// <param name="promptBuilder">系统提示词构建器。</param>
    /// <param name="retryPolicy">模型调用重试策略。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <param name="sessions">会话存储；为 <see langword="null"/> 时不启用会话记忆。</param>
    /// <param name="hooks">生命周期钩子；为 <see langword="null"/> 时不做任何拦截。</param>
    /// <param name="costEstimator">费用估算器；为 <see langword="null"/> 时不给出费用估算。</param>
    /// <param name="souls">人设来源；为 <see langword="null"/> 时系统提示词不含人设。</param>
    /// <param name="inputGuardrails">输入侧护栏；为空时不检查用户输入。</param>
    /// <param name="outputGuardrails">输出侧护栏；为空时不检查模型输出。</param>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public HttpApiAgentFactory(
        IReasoningStrategyFactory strategies,
        IToolRegistry tools,
        ITerminationStrategy termination,
        IToolExecutor executor,
        IPromptBuilder promptBuilder,
        IRetryPolicy retryPolicy,
        IOptions<AgentOptions> options,
        ILoggerFactory loggerFactory,
        ISessionStore? sessions = null,
        IAgentHooks? hooks = null,
        ICostEstimator? costEstimator = null,
        ISoulProvider? souls = null,
        IEnumerable<IInputGuardrail>? inputGuardrails = null,
        IEnumerable<IOutputGuardrail>? outputGuardrails = null)
    {
        ArgumentNullException.ThrowIfNull(strategies);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(termination);
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(promptBuilder);
        ArgumentNullException.ThrowIfNull(retryPolicy);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _strategies = strategies;
        _tools = tools;
        _termination = termination;
        _executor = executor;
        _promptBuilder = promptBuilder;
        _retryPolicy = retryPolicy;
        _options = options;
        _sessions = sessions;
        _hooks = hooks;
        _costEstimator = costEstimator;
        _souls = souls;
        _inputGuardrails = inputGuardrails?.ToArray() ?? [];
        _outputGuardrails = outputGuardrails?.ToArray() ?? [];
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// 创建一个 Agent 实例。
    /// </summary>
    /// <param name="trace">本次请求专属的轨迹输出目标。</param>
    /// <returns>构造好的 Agent。</returns>
    public IAgent Create(ITraceSink? trace = null) =>
        new Core.ReActAgent(
            _strategies,
            _tools,
            _termination,
            _executor,
            _promptBuilder,
            _retryPolicy,
            _options,
            trace,
            _sessions,
            _loggerFactory.CreateLogger<Core.ReActAgent>(),
            _hooks,
            _costEstimator,
            _souls,
            _inputGuardrails,
            _outputGuardrails);
}
