using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Termination;

namespace ReActAgent.HttpApi.Agents;

/// <summary>
/// 按请求创建 Agent 实例。
/// </summary>
/// <remarks>
/// <para><b>为什么不用容器里的单例 Agent：</b>流式响应需要**每个请求独立的轨迹输出目标**，
/// 否则多个并发请求的事件会互相串台。单例 Agent 的轨迹 sink 是固定的，
/// 无法按请求切换。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发创建。</para>
/// </remarks>
public sealed class HttpApiAgentFactory
{
    private readonly IReasoningStrategy _strategy;
    private readonly IToolRegistry _tools;
    private readonly ITerminationStrategy _termination;
    private readonly Core.Execution.ToolExecutor _executor;
    private readonly IPromptBuilder _promptBuilder;
    private readonly IRetryPolicy _retryPolicy;
    private readonly AgentOptions _options;
    private readonly ISessionStore? _sessions;
    private readonly AgentCollaborators _collaborators;
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// 使用容器中的协作者初始化工厂。
    /// </summary>
    /// <param name="strategy">推理策略。</param>
    /// <param name="tools">工具注册表。</param>
    /// <param name="termination">终止策略。</param>
    /// <param name="executor">工具执行器。</param>
    /// <param name="promptBuilder">提示词构建器。</param>
    /// <param name="retryPolicy">重试策略。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="sessions">会话存储；为 <see langword="null"/> 时不启用会话记忆。</param>
    /// <param name="collaborators">可选协作者。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public HttpApiAgentFactory(
        IReasoningStrategy strategy,
        IToolRegistry tools,
        ITerminationStrategy termination,
        Core.Execution.ToolExecutor executor,
        IPromptBuilder promptBuilder,
        IRetryPolicy retryPolicy,
        IOptions<AgentOptions> options,
        ISessionStore? sessions,
        AgentCollaborators collaborators,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(strategy);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(termination);
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(promptBuilder);
        ArgumentNullException.ThrowIfNull(retryPolicy);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(collaborators);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _strategy = strategy;
        _tools = tools;
        _termination = termination;
        _executor = executor;
        _promptBuilder = promptBuilder;
        _retryPolicy = retryPolicy;
        _options = options.Value;
        _sessions = sessions;
        _collaborators = collaborators;
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// 创建一个 Agent 实例。
    /// </summary>
    /// <param name="trace">本次请求专属的轨迹输出目标。</param>
    /// <returns>构造好的 Agent。</returns>
    public IAgent Create(ITraceSink? trace = null) =>
        new Core.ReActAgent(
            _strategy,
            _tools,
            _termination,
            _executor,
            _promptBuilder,
            _retryPolicy,
            _options,
            trace,
            _sessions,
            _loggerFactory.CreateLogger<Core.ReActAgent>(),
            _collaborators);
}
