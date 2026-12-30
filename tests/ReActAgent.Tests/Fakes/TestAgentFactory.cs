using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Termination;

namespace ReActAgent.Tests.Fakes;

/// <summary>
/// 构造测试用 Agent 的辅助工厂。
/// </summary>
public static class TestAgentFactory
{
    /// <summary>
    /// 把单价表包装为费用估算器所需的配置视图。
    /// </summary>
    /// <param name="prices">模型单价表。</param>
    /// <returns>包含给定单价的配置视图。</returns>
    public static IOptions<PricingOptions> Pricing(IReadOnlyDictionary<string, ModelPrice> prices)
    {
        var options = new PricingOptions();

        foreach (var (name, price) in prices)
        {
            options.Prices[name] = price;
        }

        return Options.Create(options);
    }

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
        ICostEstimator? costEstimator = null,
        ISoulProvider? souls = null,
        IEnumerable<IInputGuardrail>? inputGuardrails = null,
        IEnumerable<IOutputGuardrail>? outputGuardrails = null,
        ToolApprovalOptions? approvalOptions = null)
    {
        options ??= new AgentOptions();
        options.Mode = mode;

        // 统一用同一个参数视图装配策略与执行器，避免各协作者读到不同的运行参数。
        var optionsAccessor = Options.Create(options);

        var executor = new ToolExecutor(tools, Options.Create(new ToolExecutionOptions
        {
            Timeout = options.ToolTimeout,
            AllowParallel = options.ParallelToolCalls,
            MaxOutputChars = options.MaxToolOutputChars
        }),
        new ToolCallGuard(hooks, null, null, null,
            approvalOptions is null ? null : Options.Create(approvalOptions)),
        hooks);

        return new ReActAgent.Core.ReActAgent(
            new ReasoningStrategyFactory(
                [
                    new NativeToolCallStrategy(model, optionsAccessor),
                    new TextualReasoningStrategy(model, optionsAccessor)
                ],
                optionsAccessor,
                model),
            tools,
            new DefaultTerminationStrategy(optionsAccessor),
            executor,
            new ReActPromptBuilder(optionsAccessor),
            retryPolicy ?? new ExponentialBackoffRetryPolicy(optionsAccessor),
            optionsAccessor,
            trace ?? NullTraceSink.Instance,
            Wrap(sessions),
            NullLogger<ReActAgent.Core.ReActAgent>.Instance,
            hooks,
            costEstimator,
            souls,
            inputGuardrails,
            outputGuardrails);
    }

    /// <summary>
    /// 把单个会话存储包成工厂；存储为空时不启用会话记忆。
    /// </summary>
    /// <param name="sessions">会话存储。</param>
    /// <returns>只含该存储的工厂；存储为空时为 <see langword="null"/>。</returns>
    private static ISessionStoreFactory? Wrap(ISessionStore? sessions)
    {
        return sessions is null
            ? null
            : new SessionStoreFactory(
                [sessions],
                Options.Create(new SessionOptions { Storage = sessions.Mode }));
    }
}
