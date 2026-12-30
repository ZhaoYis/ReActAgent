using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;

namespace ReActAgent.Core;

/// <summary>
/// Agent 范式的公共基类。
/// </summary>
public abstract class AgentBase : IAgent
{
    private readonly IRetryPolicy _retryPolicy;

    /// <summary>
    /// 初始化基类。
    /// </summary>
    /// <param name="options">运行参数。</param>
    /// <param name="tools">工具注册表。</param>
    /// <param name="promptBuilder">系统提示词构建器。</param>
    /// <param name="retryPolicy">模型调用重试策略。</param>
    /// <param name="sessionStores">会话存储工厂；为 <see langword="null"/> 时不启用会话记忆。非空时在构造时取出与配置匹配的存储。</param>
    /// <param name="trace">轨迹输出目标；为 <see langword="null"/> 时不产生轨迹。</param>
    /// <param name="logger">日志记录器。</param>
    /// <param name="hooks">生命周期钩子；为 <see langword="null"/> 时不做任何拦截。</param>
    /// <param name="costEstimator">费用估算器；为 <see langword="null"/> 时不给出费用估算。</param>
    /// <param name="souls">人设来源；为 <see langword="null"/> 时系统提示词不含人设。</param>
    /// <param name="inputGuardrails">输入侧护栏；为 <see langword="null"/> 或空集合时不检查用户输入。</param>
    /// <param name="outputGuardrails">输出侧护栏；为 <see langword="null"/> 或空集合时不检查模型输出。</param>
    /// <param name="requestTrace">
    /// 请求级轨迹出口；为 <see langword="null"/> 时不启用请求级出口。
    /// 非空时本实例的轨迹先经该出口转发：全局出口照常收到，另可挂载仅对本次请求有效的出口。
    /// </param>
    /// <exception cref="ArgumentNullException">必填参数为 <see langword="null"/> 时抛出。</exception>
    protected AgentBase(
        IOptions<AgentOptions> options,
        IToolRegistry tools,
        IPromptBuilder promptBuilder,
        IRetryPolicy retryPolicy,
        ISessionStoreFactory? sessionStores = null,
        ITraceSink? trace = null,
        ILogger<AgentBase>? logger = null,
        IAgentHooks? hooks = null,
        ICostEstimator? costEstimator = null,
        ISoulProvider? souls = null,
        IEnumerable<IInputGuardrail>? inputGuardrails = null,
        IEnumerable<IOutputGuardrail>? outputGuardrails = null,
        IRequestTraceSink? requestTrace = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(promptBuilder);
        ArgumentNullException.ThrowIfNull(retryPolicy);

        Options = options.Value;
        Tools = tools;
        PromptBuilder = promptBuilder;
        // 存储方式在进程生命周期内不变，构造时取出即可。
        Sessions = sessionStores?.Create();
        Souls = souls;
        InputGuardrails = inputGuardrails?.ToArray() ?? [];
        OutputGuardrails = outputGuardrails?.ToArray() ?? [];
        // 请求级出口自身会转发到全局出口：两者同时生效时不会重复写入。
        Trace = requestTrace ?? trace ?? NullTraceSink.Instance;
        Hooks = hooks ?? NoOpAgentHooks.Instance;
        CostEstimator = costEstimator;
        Logger = logger ?? NullLogger<AgentBase>.Instance;

        _retryPolicy = retryPolicy;
    }

    /// <summary>
    /// 获取运行参数。
    /// </summary>
    protected AgentOptions Options { get; }

    /// <summary>
    /// 获取工具注册表。
    /// </summary>
    protected IToolRegistry Tools { get; }

    /// <summary>
    /// 获取系统提示词构建器。
    /// </summary>
    protected IPromptBuilder PromptBuilder { get; }

    /// <summary>
    /// 获取会话存储；为 <see langword="null"/> 时不启用会话记忆。
    /// </summary>
    protected ISessionStore? Sessions { get; }

    /// <summary>
    /// 获取灵魂来源；为 <see langword="null"/> 时系统提示词不含人设。
    /// </summary>
    protected ISoulProvider? Souls { get; }

    /// <summary>
    /// 获取输入侧护栏集合；为空集合时不检查用户输入。
    /// </summary>
    protected IReadOnlyList<IInputGuardrail> InputGuardrails { get; }

    /// <summary>
    /// 获取输出侧护栏集合；为空集合时不检查模型输出。
    /// </summary>
    protected IReadOnlyList<IOutputGuardrail> OutputGuardrails { get; }

    /// <summary>
    /// 获取轨迹输出目标。
    /// </summary>
    protected ITraceSink Trace { get; }

    /// <summary>
    /// 获取生命周期钩子。
    /// </summary>
    protected IAgentHooks Hooks { get; }

    /// <summary>
    /// 获取费用估算器；为 <see langword="null"/> 时不给出费用估算。
    /// </summary>
    protected ICostEstimator? CostEstimator { get; }

    /// <summary>
    /// 获取日志记录器。
    /// </summary>
    protected ILogger<AgentBase> Logger { get; }

    /// <summary>
    /// 在全新会话中执行一次任务。
    /// </summary>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>任务结果。</returns>
    public abstract Task<AgentResult> RunAsync(string userInput, CancellationToken ct = default);

    /// <summary>
    /// 在既有会话中继续执行一次任务。
    /// </summary>
    /// <param name="sessionId">会话标识；不存在时会自动创建。</param>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>任务结果。</returns>
    public abstract Task<AgentResult> ResumeAsync(string sessionId, string userInput, CancellationToken ct = default);

    /// <summary>
    /// 使用结构化决策恢复一个挂起会话。
    /// </summary>
    /// <param name="sessionId">挂起会话的标识。</param>
    /// <param name="decision">用户对待处理交互提交的决策。</param>
    /// <param name="ct">用于中止恢复任务的取消令牌。</param>
    /// <returns>恢复后的执行结果。</returns>
    public virtual Task<AgentResult> ResumeWithDecisionAsync(
        string sessionId,
        PendingInteractionDecision decision,
        CancellationToken ct = default)
    {
        return ResumeAsync(sessionId, decision.Value, ct);
    }

    /// <summary>
    /// 执行一次任务：建立时间预算、装配消息、调用范式实现。
    /// </summary>
    /// <param name="sessionId">会话标识；为 <see langword="null"/> 时不启用会话记忆。</param>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="core">范式实现，接收装配好的消息并返回任务结果。</param>
    /// <param name="ct">取消令牌。</param>
    /// <param name="decision">恢复挂起交互时提交的用户决策；普通任务为 <see langword="null"/>。</param>
    /// <returns>任务结果。</returns>
    /// <exception cref="AgentTimeoutException">任务超出 <see cref="AgentOptions.TaskTimeout"/> 时间预算时抛出。</exception>
    /// <exception cref="GuardrailViolationException">输入被护栏拒绝时抛出，模型不会被调用。</exception>
    protected async Task<AgentResult> ExecuteTaskAsync(
        string? sessionId,
        string userInput,
        Func<AgentRunContext, CancellationToken, Task<AgentResult>> core,
        CancellationToken ct = default,
        PendingInteractionDecision? decision = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userInput);
        ArgumentNullException.ThrowIfNull(core);

        // 输入护栏先于任何模型调用执行：被拒绝的输入不应产生 token 消耗。
        EvaluateInputGuardrails(userInput);

        using var budget = CreateTimeBudget(ct);
        var token = budget?.Token ?? ct;

        try
        {
            var scope = await PrepareScopeAsync(sessionId, userInput, token, decision).ConfigureAwait(false);

            return await core(scope, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (budget is not null && !ct.IsCancellationRequested)
        {
            throw new AgentTimeoutException(Options.TaskTimeout);
        }
    }

    /// <summary>
    /// 装配本次任务的消息：会话历史、系统消息与用户输入。
    /// </summary>
    /// <param name="sessionId">会话标识；为 <see langword="null"/> 时不启用会话记忆。</param>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌。</param>
    /// <param name="decision">恢复挂起交互时提交的用户决策；普通任务为 <see langword="null"/>。</param>
    /// <returns>本次任务的消息范围。</returns>
    protected async Task<AgentRunContext> PrepareScopeAsync(
        string? sessionId,
        string userInput,
        CancellationToken ct = default,
        PendingInteractionDecision? decision = null)
    {
        var messages = new List<ChatMessage>();
        AgentSession? session = null;

        if (Sessions is not null && sessionId is not null && Options.EnableSessionMemory)
        {
            session = await Sessions.GetOrCreateAsync(sessionId, ct).ConfigureAwait(false);
            messages.AddRange(session.Messages);
        }

        var systemMessage = messages.Find(m => m.Role == ChatRole.System)
                            ?? ChatMessage.System(ComposeSystemPrompt());

        if (!messages.Exists(m => m.Role == ChatRole.System))
        {
            messages.Insert(0, systemMessage);
        }

        var appendedFrom = messages.Count;

        var context = new AgentRunContext(sessionId, messages, appendedFrom, systemMessage);

        if (session is { State: AgentSessionState.Suspended, PendingToolCall: { } pending })
        {
            var interaction = session.PendingInteraction;
            var answer = ResolvePendingAnswer(interaction, decision, userInput);
            context.ResumedPendingCall = pending;
            context.ResumedPendingInteraction = interaction;
            context.InteractionDecision = decision;

            if (interaction?.Kind != PendingInteractionKind.Approval)
            {
                context.Append(ChatMessage.Tool(pending.Id, answer));
            }
        }
        else if (decision is not null)
        {
            throw new InvalidOperationException("当前会话没有等待处理的交互。");
        }
        else
        {
            context.Append(ChatMessage.User(userInput));
        }

        return context;
    }

    private static string ResolvePendingAnswer(
        PendingInteraction? interaction,
        PendingInteractionDecision? decision,
        string userInput)
    {
        if (interaction is null)
        {
            if (decision is not null)
            {
                throw new InvalidOperationException("会话中不存在待处理交互。");
            }

            return userInput;
        }

        if (decision is null)
        {
            if (interaction.Kind == PendingInteractionKind.Question)
            {
                return userInput;
            }

            throw new InvalidOperationException("此交互必须通过结构化决策提交。");
        }

        if (!string.Equals(decision.InteractionId, interaction.Id, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("决策与当前待处理交互不匹配。");
        }

        if (string.IsNullOrWhiteSpace(decision.Value))
        {
            throw new InvalidOperationException("交互决策不能为空。");
        }

        return interaction.Kind switch
        {
            PendingInteractionKind.Question => decision.Value,
            PendingInteractionKind.Choice => interaction.Options.FirstOrDefault(option =>
                                                     string.Equals(option.Value, decision.Value,
                                                         StringComparison.Ordinal))
                                                 ?.Label
                                             ?? throw new InvalidOperationException("提交的选项不属于当前交互。"),
            PendingInteractionKind.Approval when decision.Value is "approve" or "reject" => decision.Value,
            PendingInteractionKind.Approval => throw new InvalidOperationException("授权决策必须是 approve 或 reject。"),
            _ => throw new InvalidOperationException("无法识别待处理交互类型。")
        };
    }

    /// <summary>
    /// 追加一条本次任务新增的消息。
    /// </summary>
    /// <param name="scope">本次任务的消息范围。</param>
    /// <param name="message">要追加的消息。</param>
    /// <remarks>
    /// 消息历史由基类持有：派生类只经此入口追加。
    /// </remarks>
    protected void AppendMessage(AgentRunContext scope, ChatMessage message)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(message);

        scope.Append(message);
    }

    /// <summary>
    /// 把本次新增的消息提交到会话。
    /// </summary>
    /// <param name="scope">本次任务的消息范围。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步提交操作的任务。</returns>
    protected async Task CommitSessionAsync(AgentRunContext scope, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (Sessions is null || scope.SessionId is null || !Options.EnableSessionMemory)
        {
            return;
        }

        var appended = scope.PersistedMessages();

        await Sessions
            .UpdateAsync(
                scope.SessionId,
                session => MergeSession(
                    session,
                    scope.SystemMessage,
                    appended,
                    scope.SessionState,
                    scope.PendingToolCall,
                    scope.PendingInteraction),
                ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 执行输入侧护栏判定。
    /// </summary>
    /// <param name="input">用户的原始输入。</param>
    /// <exception cref="GuardrailViolationException">任一护栏判定为拒绝时抛出。</exception>
    protected void EvaluateInputGuardrails(string input)
    {
        foreach (var guardrail in InputGuardrails)
        {
            var verdict = guardrail.Evaluate(input);

            if (!verdict.IsAllowed)
            {
                throw new GuardrailViolationException("输入", verdict.Reason ?? "护栏未给出原因。");
            }
        }
    }

    /// <summary>
    /// 组装任务结果。
    /// </summary>
    /// <param name="content">最终答案。</param>
    /// <param name="steps">本次产生的轨迹步骤。</param>
    /// <param name="usage">token 用量汇总。</param>
    /// <param name="iterations">完成的轮数。</param>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="modelName">实际使用的模型名，用于费用估算。</param>
    /// <returns>任务结果。</returns>
    protected AgentResult BuildResult(
        string content,
        IReadOnlyList<AgentStep> steps,
        TokenUsage? usage,
        int iterations,
        string? sessionId,
        string? modelName)
    {
        // 对外交付的文本先脱敏：护栏判定的应当是用户真正看到的内容。
        var safeContent = RedactOutput(content);

        return new AgentResult
        {
            Content = safeContent,
            Steps = RedactSteps(steps),
            Usage = usage,
            Iterations = iterations,
            SessionId = sessionId,
            EstimatedCost = CostEstimator?.Estimate(usage, modelName)
        };
    }

    /// <summary>
    /// 对模型输出做密钥脱敏。
    /// </summary>
    /// <param name="content">原始输出文本。</param>
    /// <returns>脱敏后的文本。</returns>
    /// <remarks>
    /// 轨迹侧一直有脱敏，但最终答案没有——模型把凭据原样吐给用户是真实存在的风险。
    /// 会话历史保持原文：模型后续轮次需要看到自己说过的话，脱敏只作用于对外交付的视图。
    /// 流式增量不做脱敏：内容在到达用户之前已逐字输出，无法回溯。
    /// </remarks>
    protected virtual string RedactOutput(string content)
    {
        return SecretRedactor.Redact(content);
    }

    /// <summary>
    /// 对最终答案执行输出侧策略：先脱敏，再允许宿主改写，最后校验护栏。
    /// </summary>
    /// <param name="content">原始输出文本。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>可以对外交付的文本。</returns>
    /// <exception cref="GuardrailViolationException">宿主拒绝交付或任一护栏判定为拒绝时抛出。</exception>
    /// <remarks>
    /// <para>派生类必须在写入会话与发射轨迹之前调用本方法：
    /// 被拒绝的答案不应落进会话历史，也不应出现在轨迹里。</para>
    /// <para>改写后的文本会重新脱敏：宿主在改写时同样可能引入敏感内容。</para>
    /// </remarks>
    protected async Task<string> ApplyOutputPoliciesAsync(string content, CancellationToken ct = default)
    {
        var safeContent = RedactOutput(content);

        string? rewritten;

        try
        {
            rewritten = await Hooks.OnRewriteFinalAnswerAsync(safeContent, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 钩子失效不应让 Agent 完全不可用：保留原答案并继续校验护栏。
            Logger.LogWarning(ex, "改写最终答案的钩子抛出异常，保留原答案。");
            rewritten = safeContent;
        }

        if (rewritten is null)
        {
            throw new GuardrailViolationException("输出", "宿主钩子拒绝交付该答案。");
        }

        safeContent = RedactOutput(rewritten);

        EvaluateOutputGuardrails(safeContent);

        return safeContent;
    }

    /// <summary>
    /// 执行输出侧护栏判定。
    /// </summary>
    /// <param name="content">脱敏后的输出文本。</param>
    /// <exception cref="GuardrailViolationException">任一护栏判定为拒绝时抛出。</exception>
    protected void EvaluateOutputGuardrails(string content)
    {
        foreach (var guardrail in OutputGuardrails)
        {
            var verdict = guardrail.Evaluate(content);

            if (!verdict.IsAllowed)
            {
                throw new GuardrailViolationException("输出", verdict.Reason ?? "护栏未给出原因。");
            }
        }
    }

    /// <summary>
    /// 对轨迹步骤中的最终答案做脱敏。
    /// </summary>
    /// <param name="steps">原始步骤集合。</param>
    /// <returns>脱敏后的步骤集合。</returns>
    private static IReadOnlyList<AgentStep> RedactSteps(IReadOnlyList<AgentStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        List<AgentStep>? redacted = null;

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];

            if (step.Phase != AgentStepPhase.FinalAnswer || step.FinalAnswer is not { } answer)
            {
                continue;
            }

            redacted ??= [.. steps];
            redacted[i] = step with { FinalAnswer = SecretRedactor.Redact(answer) };
        }

        return redacted ?? steps;
    }

    /// <summary>
    /// 按预算裁剪送往模型的消息视图。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <returns>裁剪后的消息视图。</returns>
    /// <remarks>
    /// 字符预算与 token 预算同时生效：两条预算都只丢弃完整回合，
    /// 叠加执行后消息序列仍满足协议要求。
    /// </remarks>
    protected IReadOnlyList<ChatMessage> TrimContext(IReadOnlyList<ChatMessage> messages)
    {
        var trimmed = ContextTrimmer.Trim(messages, Options.MaxContextChars);

        if (Options.MaxContextTokens > 0)
        {
            trimmed = ContextTrimmer.TrimByTokens(trimmed, Options.MaxContextTokens, TokenEstimator.Default);
        }

        return trimmed;
    }

    /// <summary>
    /// 发送一条轨迹事件。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    protected void EmitEvent(TraceEvent traceEvent)
    {
        ArgumentNullException.ThrowIfNull(traceEvent);

        try
        {
            Trace.OnEvent(Stamp(traceEvent));
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "轨迹事件写入失败，事件类型 {EventType}。", traceEvent.Type);
        }
    }

    /// <summary>
    /// 发送一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    /// <remarks>
    /// 步骤与事件走同一个发出口：两处各写一份打标逻辑，迟早会漂移。
    /// 写入失败只记日志：轨迹是旁路能力，不应中断 Agent 主流程。
    /// </remarks>
    protected void EmitStep(AgentStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        try
        {
            Trace.OnStep(Stamp(step));
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "轨迹步骤写入失败，阶段 {Phase}。", step.Phase);
        }
    }

    /// <summary>
    /// 给轨迹记录打上执行体名称。
    /// </summary>
    /// <typeparam name="T">轨迹记录类型。</typeparam>
    /// <param name="record">待打标的记录。</param>
    /// <param name="agentName">记录已有的来源名；为空时使用本 Agent 的名称。</param>
    /// <param name="stamp">打标函数。</param>
    /// <returns>带来源名的记录；无需打标时原样返回。</returns>
    /// <remarks>
    /// 已有来源名时不覆盖：调用方显式指定的值优先于 Agent 的默认名。
    /// </remarks>
    private T Stamp<T>(T record, string? agentName, Func<T, string?, T> stamp)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (agentName is not null)
        {
            return record;
        }

        var name = Options.AgentName;

        return string.IsNullOrWhiteSpace(name) ? record : stamp(record, name);
    }

    /// <summary>
    /// 给轨迹事件打上执行体名称。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    /// <returns>带来源名的事件。</returns>
    private TraceEvent Stamp(TraceEvent traceEvent)
    {
        return Stamp(traceEvent, traceEvent.AgentName, static (e, name) => e with { AgentName = name });
    }

    /// <summary>
    /// 给轨迹步骤打上执行体名称。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    /// <returns>带来源名的步骤。</returns>
    private AgentStep Stamp(AgentStep step)
    {
        return Stamp(step, step.AgentName, static (s, name) => s with { AgentName = name });
    }

    /// <summary>
    /// 安全地调用一个钩子。
    /// </summary>
    /// <param name="notification">钩子调用。</param>
    /// <param name="description">钩子用途描述，用于日志定位。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    protected async Task SafeNotifyAsync(
        Func<CancellationToken, Task> notification,
        string description,
        CancellationToken ct = default)
    {
        try
        {
            await notification(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "{Description}钩子抛出异常。", description);
        }
    }

    /// <summary>
    /// 通知宿主钩子本轮推理已完成。
    /// </summary>
    /// <param name="thought">本轮推理产出的思考文本；可能为空。</param>
    /// <param name="toolCalls">本轮请求的工具调用集合。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    protected Task NotifyReasoningCompletedAsync(
        string? thought,
        IReadOnlyList<ToolCall> toolCalls,
        CancellationToken ct = default)
    {
        return SafeNotifyAsync(
            token => Hooks.OnReasoningCompletedAsync(thought ?? string.Empty, toolCalls, token),
            "推理完成",
            ct);
    }

    /// <summary>
    /// 通知宿主钩子任务即将终止。
    /// </summary>
    /// <param name="reason">终止原因标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    protected Task NotifyTerminationAsync(string reason, CancellationToken ct = default)
    {
        return SafeNotifyAsync(token => Hooks.OnBeforeTerminationAsync(reason, token), "终止前", ct);
    }

    /// <summary>
    /// 通知宿主钩子最终答案已产生。
    /// </summary>
    /// <param name="answer">最终答案文本。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    protected Task NotifyFinalAnswerAsync(string answer, CancellationToken ct = default)
    {
        return SafeNotifyAsync(token => Hooks.OnFinalAnswerAsync(answer, token), "最终答案", ct);
    }

    /// <summary>
    /// 对模型调用套用重试策略，失败时记录错误事件并上抛。
    /// </summary>
    /// <typeparam name="T">调用产出的类型。</typeparam>
    /// <param name="operation">被调用的操作。</param>
    /// <param name="shouldRetry">判定异常是否值得重试。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>调用的产出。</returns>
    protected async Task<T> ExecuteWithRetryAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        Func<Exception, bool> shouldRetry,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(shouldRetry);

        try
        {
            return await _retryPolicy.ExecuteAsync(operation, shouldRetry, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            EmitEvent(new TraceEvent
            {
                Type = TraceEventType.Error,
                Timestamp = DateTimeOffset.UtcNow,
                ErrorName = ModelErrorNames.Classify(ex),
                ErrorReason = ex.Message,
                IsError = true
            });

            throw;
        }
    }

    /// <summary>
    /// 本次任务的消息上下文。
    /// </summary>
    protected sealed class AgentRunContext
    {
        private readonly List<ChatMessage> _messages;
        private readonly List<ChatMessage> _persisted = [];

        /// <summary>
        /// 初始化消息上下文。
        /// </summary>
        /// <param name="sessionId">会话标识。</param>
        /// <param name="messages">会话历史 + 系统消息 + 本次新增。</param>
        /// <param name="appendedFrom">本次新增消息的起始下标。</param>
        /// <param name="systemMessage">本次使用的系统消息。</param>
        internal AgentRunContext(
            string? sessionId,
            List<ChatMessage> messages,
            int appendedFrom,
            ChatMessage systemMessage)
        {
            SessionId = sessionId;
            _messages = messages;
            AppendedFrom = appendedFrom;
            SystemMessage = systemMessage;
        }

        /// <summary>
        /// 获取会话标识；为 <see langword="null"/> 时不启用会话记忆。
        /// </summary>
        public string? SessionId { get; internal set; }

        /// <summary>
        /// 获取完整消息历史：会话历史 + 系统消息 + 本次新增。
        /// </summary>
        public IReadOnlyList<ChatMessage> Messages => _messages;

        /// <summary>
        /// 获取本次新增消息的起始下标。
        /// </summary>
        public int AppendedFrom { get; }

        /// <summary>
        /// 获取本次使用的系统消息。
        /// </summary>
        public ChatMessage SystemMessage { get; }

        /// <summary>
        /// 获取本次执行补上的挂起工具调用。
        /// </summary>
        /// <remarks>
        /// 非空表示本次运行从挂起交互恢复；自由回答会作为工具结果追加，授权决策则会执行保存的原始调用。
        /// </remarks>
        internal ToolCall? ResumedPendingCall { get; set; }

        /// <summary>
        /// 获取或设置本次执行结束后的会话状态。
        /// </summary>
        internal AgentSessionState SessionState { get; set; } = AgentSessionState.Active;

        /// <summary>
        /// 获取或设置挂起时等待人工输入的工具调用。
        /// </summary>
        internal ToolCall? PendingToolCall { get; set; }

        /// <summary>
        /// 获取或设置挂起时等待处理的用户交互。
        /// </summary>
        internal PendingInteraction? PendingInteraction { get; set; }

        /// <summary>
        /// 获取本次恢复时对应的交互。
        /// </summary>
        internal PendingInteraction? ResumedPendingInteraction { get; set; }

        /// <summary>
        /// 获取本次提交的结构化决策。
        /// </summary>
        internal PendingInteractionDecision? InteractionDecision { get; set; }

        /// <summary>
        /// 追加一条本次新增的消息。
        /// </summary>
        /// <param name="message">要追加的消息。</param>
        internal void Append(ChatMessage message)
        {
            _messages.Add(message);
            _persisted.Add(message);
        }

        /// <summary>
        /// 追加一条只在本次任务内有效的消息。
        /// </summary>
        /// <param name="message">本次任务内使用的消息。</param>
        /// <param name="persistedMessage">写入会话历史的消息（通常是占位说明）。</param>
        /// <remarks>
        /// 两者内容不同但角色与工具调用标识必须一致：
        /// 会话历史里"工具调用与结果"的配对关系不能被破坏。
        /// </remarks>
        internal void AppendTransient(ChatMessage message, ChatMessage persistedMessage)
        {
            _messages.Add(message);
            _persisted.Add(persistedMessage);
        }

        /// <summary>
        /// 获取本次新增消息中应写入会话历史的部分。
        /// </summary>
        /// <returns>应持久化的消息集合，顺序与本次执行一致。</returns>
        internal IReadOnlyList<ChatMessage> PersistedMessages()
        {
            return _persisted;
        }
    }

    /// <summary>
    /// 合成系统提示词：人设在前，基础提示词在后。
    /// </summary>
    /// <returns>系统提示词文本。</returns>
    protected string ComposeSystemPrompt()
    {
        var basePrompt = Options.SystemPrompt ?? PromptBuilder.BuildSystemPrompt(Tools.Definitions);
        var soul = Souls?.Current();

        if (soul is null || string.IsNullOrWhiteSpace(soul.Description))
        {
            return basePrompt;
        }

        return $"{soul.Description}\n\n{basePrompt}";
    }

    /// <summary>
    /// 合并会话内容：保留既有消息与系统消息，追加本次新增部分。
    /// </summary>
    /// <param name="session">会话当前快照。</param>
    /// <param name="systemMessage">本次使用的系统消息。</param>
    /// <param name="appended">本次新增的消息。</param>
    /// <param name="state">本次执行结束后的会话状态。</param>
    /// <param name="pendingToolCall">挂起时等待人工输入的工具调用；其它状态为 <see langword="null"/>。</param>
    /// <param name="pendingInteraction">挂起时等待用户处理的交互；其它状态为 <see langword="null"/>。</param>
    /// <returns>合并后的会话快照。</returns>
    protected static AgentSession MergeSession(
        AgentSession session,
        ChatMessage systemMessage,
        IReadOnlyList<ChatMessage> appended,
        AgentSessionState state = AgentSessionState.Active,
        ToolCall? pendingToolCall = null,
        PendingInteraction? pendingInteraction = null)
    {
        var existing = session.Messages;

        var withSystem = existing.Any(m => m.Role == ChatRole.System)
            ? existing
            : [systemMessage, .. existing];

        return session with
        {
            Messages = [.. withSystem, .. appended],
            State = state,
            PendingToolCall = pendingToolCall,
            PendingInteraction = pendingInteraction
        };
    }

    /// <summary>
    /// 按运行参数建立任务时间预算。
    /// </summary>
    /// <param name="ct">取消令牌。</param>
    /// <returns>时间预算；未设置上限时返回 <see langword="null"/>。</returns>
    protected CancellationTokenSource? CreateTimeBudget(CancellationToken ct)
    {
        if (Options.TaskTimeout <= TimeSpan.Zero)
        {
            return null;
        }

        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        source.CancelAfter(Options.TaskTimeout);
        return source;
    }
}
