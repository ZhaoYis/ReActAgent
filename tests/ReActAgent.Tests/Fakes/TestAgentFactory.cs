using Microsoft.Extensions.Logging.Abstractions;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Termination;

namespace ReActAgent.Tests.Fakes;

/// <summary>
/// 构造测试用 Agent 的辅助工厂。
/// </summary>
public static class TestAgentFactory
{
    /// <summary>
    /// 按给定配置创建被测 Agent。
    /// </summary>
    /// <param name="model">模型客户端替身。</param>
    /// <param name="tools">工具注册表。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="mode">推理模式。</param>
    /// <param name="trace">轨迹输出目标。</param>
    /// <param name="sessions">会话存储。</param>
    /// <param name="retryPolicy">重试策略。</param>
    /// <param name="hooks">生命周期钩子。</param>
    /// <param name="costEstimator">费用估算器。</param>
    /// <param name="souls">灵魂来源；为 <see langword="null"/> 时系统提示词不含人设。</param>
    /// <param name="inputGuardrails">输入侧护栏；为 <see langword="null"/> 时不检查输入。</param>
    /// <param name="outputGuardrails">输出侧护栏；为 <see langword="null"/> 时不检查输出。</param>
    /// <param name="approvalOptions">工具审批策略；为 <see langword="null"/> 时采用默认策略。</param>
    /// <returns>构造好的 Agent。</returns>
    public static ReActAgent.Core.ReActAgent Create(
        IChatModel model,
        IToolRegistry tools,
        AgentOptions? options = null,
        ReActMode mode = ReActMode.NativeToolCall,
        ITraceSink? trace = null,
        ISessionStore? sessions = null,
        IRetryPolicy? retryPolicy = null,
        IAgentHooks? hooks = null,
        CostEstimator? costEstimator = null,
        ISoulProvider? souls = null,
        IReadOnlyList<IInputGuardrail>? inputGuardrails = null,
        IReadOnlyList<IOutputGuardrail>? outputGuardrails = null,
        ToolApprovalOptions? approvalOptions = null)
    {
        options ??= new AgentOptions();
        options.Mode = mode;

        var strategy = ReasoningStrategyFactory.Create(mode, model, options);

        var termination = new CompositeTerminationStrategy(
        [
            new FinalAnswerTerminationStrategy(),
            new MaxIterationsTerminationStrategy(options.MaxIterations),
            new ConsecutiveErrorTerminationStrategy(options.MaxConsecutiveErrors),
        ]);

        var executor = new ToolExecutor(tools, new ToolExecutionOptions
        {
            Timeout = options.ToolTimeout,
            AllowParallel = options.ParallelToolCalls,
            MaxOutputChars = options.MaxToolOutputChars,
        }, collaborators: new ToolExecutionCollaborators(Hooks: hooks), approvalOptions: approvalOptions);

        return new ReActAgent.Core.ReActAgent(
            strategy,
            tools,
            termination,
            executor,
            new ReActPromptBuilder(mode),
            retryPolicy ?? new ExponentialBackoffRetryPolicy(0, TimeSpan.Zero),
            options,
            trace ?? NullTraceSink.Instance,
            sessions,
            NullLogger<ReActAgent.Core.ReActAgent>.Instance,
            new AgentCollaborators(
                Hooks: hooks,
                CostEstimator: costEstimator,
                Souls: souls,
                InputGuardrails: inputGuardrails,
                OutputGuardrails: outputGuardrails));
    }
}
