using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Termination;
namespace ReActAgent.Core;

/// <summary>
/// 驱动"推理—行动—观测"循环的通用 ReAct 智能体。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>本类只负责循环编排——决定何时推理、何时执行工具、
/// 何时把观测回喂模型、何时收敛并给出最终答案。
/// 如何推理由 <see cref="IReasoningStrategy"/> 决定，
/// 何时终止由 <see cref="ITerminationStrategy"/> 决定，
/// 工具如何执行由 <see cref="ToolExecutor"/> 决定。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发使用；
/// 但并发使用同一会话标识时，消息历史可能相互覆盖，
/// 因此建议每个并发任务使用独立的会话标识。</para>
/// <para><b>失败语义：</b>工具失败会被降级为错误观测回喂模型，不中断流程；
/// 模型调用失败在重试耗尽后上抛；迭代超限抛出
/// <see cref="MaxIterationsExceededException"/>；
/// 任务超出 <see cref="AgentOptions.TaskTimeout"/> 时间预算抛出
/// <see cref="AgentTimeoutException"/>。</para>
/// </remarks>
public sealed class ReActAgent : IAgent
{
    private readonly IReasoningStrategy _strategy;
    private readonly IToolRegistry _tools;
    private readonly ITerminationStrategy _termination;
    private readonly ToolExecutor _executor;
    private readonly IPromptBuilder _promptBuilder;
    private readonly IRetryPolicy _retryPolicy;
    private readonly AgentOptions _options;
    private readonly ISessionStore? _sessions;
    private readonly ITraceSink _trace;
    private readonly IAgentHooks _hooks;
    private readonly CostEstimator? _costEstimator;
    private readonly ISoulProvider? _souls;
    private readonly ILogger<ReActAgent> _logger;

    /// <summary>
    /// 使用给定的协作对象初始化智能体。
    /// </summary>
    /// <param name="strategy">推理策略。</param>
    /// <param name="tools">工具注册表。</param>
    /// <param name="termination">终止策略。</param>
    /// <param name="executor">工具执行器。</param>
    /// <param name="promptBuilder">系统提示词构建器。</param>
    /// <param name="retryPolicy">模型调用重试策略。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="trace">可选的轨迹输出目标。</param>
    /// <param name="sessions">可选的会话存储；为 <see langword="null"/> 时不启用会话记忆。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <param name="collaborators">可选的可插拔协作者（生命周期钩子、费用估算器）。</param>
    /// <exception cref="ArgumentNullException">必填参数为 <see langword="null"/> 时抛出。</exception>
    public ReActAgent(
        IReasoningStrategy strategy,
        IToolRegistry tools,
        ITerminationStrategy termination,
        ToolExecutor executor,
        IPromptBuilder promptBuilder,
        IRetryPolicy retryPolicy,
        AgentOptions options,
        ITraceSink? trace = null,
        ISessionStore? sessions = null,
        ILogger<ReActAgent>? logger = null,
        AgentCollaborators? collaborators = null)
    {
        ArgumentNullException.ThrowIfNull(strategy);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(termination);
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(promptBuilder);
        ArgumentNullException.ThrowIfNull(retryPolicy);
        ArgumentNullException.ThrowIfNull(options);

        _strategy = strategy;
        _tools = tools;
        _termination = termination;
        _executor = executor;
        _promptBuilder = promptBuilder;
        _retryPolicy = retryPolicy;
        _options = options;
        _trace = trace ?? NullTraceSink.Instance;
        _sessions = sessions;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ReActAgent>.Instance;
        _hooks = collaborators?.Hooks ?? NoOpAgentHooks.Instance;
        _costEstimator = collaborators?.CostEstimator;
        _souls = collaborators?.Souls;
    }

    /// <summary>
    /// 在全新会话中执行一次 ReAct 任务。
    /// </summary>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的推理与工具执行。</param>
    /// <returns>包含最终答案与完整轨迹的执行结果。</returns>
    /// <exception cref="MaxIterationsExceededException">达到迭代上限仍未产出最终答案时抛出。</exception>
    /// <exception cref="ModelInvocationException">模型调用失败且重试耗尽时抛出。</exception>
    /// <exception cref="AgentTimeoutException">任务超出 <see cref="AgentOptions.TaskTimeout"/> 时间预算时抛出。</exception>
    public Task<AgentResult> RunAsync(string userInput, CancellationToken ct = default) =>
        RunInternalAsync(sessionId: null, userInput, ct);

    /// <summary>
    /// 在既有会话中继续执行一次 ReAct 任务，模型可利用历史上下文。
    /// </summary>
    /// <param name="sessionId">会话标识；不存在时会自动创建。</param>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的推理与工具执行。</param>
    /// <returns>包含最终答案与完整轨迹的执行结果。</returns>
    /// <exception cref="MaxIterationsExceededException">达到迭代上限仍未产出最终答案时抛出。</exception>
    /// <exception cref="ModelInvocationException">模型调用失败且重试耗尽时抛出。</exception>
    /// <exception cref="AgentTimeoutException">任务超出 <see cref="AgentOptions.TaskTimeout"/> 时间预算时抛出。</exception>
    public Task<AgentResult> ResumeAsync(string sessionId, string userInput, CancellationToken ct = default) =>
        RunInternalAsync(sessionId, userInput, ct);

    private async Task<AgentResult> RunInternalAsync(string? sessionId, string userInput, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userInput);

        using var budget = CreateTimeBudget(ct);
        var token = budget?.Token ?? ct;

        try
        {
            return await ExecuteLoopAsync(sessionId, userInput, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (budget is not null && !ct.IsCancellationRequested)
        {
            // 预算到期而用户没有主动取消：语义上是"任务超时"，必须与用户中断区分开，
            // 否则宿主只能统一提示"已取消"，用户无法判断原因。
            throw new AgentTimeoutException(_options.TaskTimeout);
        }
    }

    private async Task<AgentResult> ExecuteLoopAsync(string? sessionId, string userInput, CancellationToken token)
    {
        var batch = await BuildInitialMessagesAsync(sessionId, userInput, token).ConfigureAwait(false);
        var messages = batch.Messages;

        var steps = new List<AgentStep>();
        var usage = new TokenUsageTotals();
        var consecutiveErrors = 0;

        // 记录本次执行实际使用的模型：费用估算按模型单价换算。
        string? modelName = null;

        var turnStartedAt = DateTimeOffset.UtcNow;
        EmitEvent(new TraceEvent
        {
            Type = TraceEventType.TurnStart,
            Timestamp = turnStartedAt,
        });

        for (var iteration = 0; iteration < _options.MaxIterations; iteration++)
        {
            var modelStartedAt = DateTimeOffset.UtcNow;

            // 裁剪只作用于发往模型的视图，不改动会话里的完整历史：
            // 会话要保留全部内容，只有模型看到的上下文需要有界。
            var requestMessages = ContextTrimmer.Trim(messages, _options.MaxContextChars);

            var step = await NextStepWithRetryAsync(requestMessages, token).ConfigureAwait(false);
            var modelCompletedAt = DateTimeOffset.UtcNow;

            usage.Add(step.Usage);
            modelName ??= string.IsNullOrWhiteSpace(step.ModelName) ? null : step.ModelName;
            RecordModelCall(iteration, step, modelStartedAt, modelCompletedAt);
            await NotifyReasoningCompletedAsync(step, token).ConfigureAwait(false);

            if (step.Kind == ReasoningStepKind.FinalAnswer)
            {
                // 交给终止策略判定：终止原因以策略的判定为准，
                // Agent 与策略对“何时收敛”的认知保持一致。
                var finalDecision = _termination.ShouldTerminate(new TerminationContext
                {
                    Iteration = iteration + 1,
                    Messages = messages,
                    HasToolCalls = false,
                    HasFinalAnswer = true,
                    ConsecutiveErrors = consecutiveErrors,
                });

                var finalReason = finalDecision.ShouldTerminate
                    ? finalDecision.Reason.ToWireName()
                    : TerminationReason.FinalAnswer.ToWireName();

                await NotifyTerminationAsync(finalReason, token).ConfigureAwait(false);

                return await CompleteAsync(
                    sessionId,
                    batch,
                    steps,
                    usage,
                    iteration,
                    step.FinalAnswer ?? string.Empty,
                    modelStartedAt,
                    modelCompletedAt,
                    finalReason,
                    modelName,
                    token).ConfigureAwait(false);
            }

            if (step.Kind == ReasoningStepKind.Unknown)
            {
                // 模型没有遵守协议格式：回填一条纠正提示让它重来，而不是直接失败。
                _logger.LogDebug("第 {Iteration} 轮未能解析出行动或答案，回填格式纠正提示。", iteration);
                messages.Add(ChatMessage.User(
                    "[系统提示] 上一条回复未能被解析为可执行的行动或最终答案。"
                    + "请严格按约定格式回复：需要调用工具时输出 Action 与 Action Input；信息足够时直接输出 Final Answer。"));
                continue;
            }

            RecordReasoning(iteration, step, steps, modelStartedAt, modelCompletedAt);

            messages.Add(ChatMessage.Assistant(step.Thought ?? string.Empty, step.ToolCalls));
            RecordActions(iteration, step.ToolCalls, steps);

            var results = await _executor.ExecuteAsync(step.ToolCalls, sessionId, token).ConfigureAwait(false);
            var allFailed = AppendObservations(iteration, step.ToolCalls, results, messages, steps);

            consecutiveErrors = allFailed ? consecutiveErrors + 1 : 0;

            var decision = _termination.ShouldTerminate(new TerminationContext
            {
                Iteration = iteration + 1,
                Messages = messages,
                HasToolCalls = true,
                ConsecutiveErrors = consecutiveErrors,
            });

            if (decision.ShouldTerminate)
            {
                if (decision.Reason == TerminationReason.MaxIterations)
                {
                    // 迭代上限由终止策略判定：不再继续消耗预算，
                    // 直接以异常收敛，异常里带上已产生的轨迹供排查。
                    break;
                }

                _logger.LogInformation("ReAct 循环因 {Reason} 提前终止：{Detail}", decision.Reason, decision.Detail);

                await NotifyTerminationAsync(decision.Reason.ToWireName(), token).ConfigureAwait(false);

                var lastObservation = results.Count > 0 ? results[^1].Content : "Agent 已停止执行。";
                var completedAt = DateTimeOffset.UtcNow;
                return await CompleteAsync(
                    sessionId,
                    batch,
                    steps,
                    usage,
                    iteration,
                    lastObservation,
                    modelStartedAt,
                    completedAt,
                    decision.Reason.ToWireName(),
                    modelName,
                    token).ConfigureAwait(false);
            }
        }

        throw new MaxIterationsExceededException(_options.MaxIterations, steps);
    }

    /// <summary>
    /// 组装本次任务的消息历史。
    /// </summary>
    /// <param name="sessionId">会话标识；为 <see langword="null"/> 时不启用会话记忆。</param>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>消息装配结果，含回喂模型的消息与本次新增部分的边界。</returns>
    /// <remarks>
    /// 装配结果同时记录“本次新增消息从哪里开始”：
    /// 会话提交时只追加新增部分，用本地全量消息覆盖会话
    /// 会把并发续接时别的任务写入的消息整段丢掉。
    /// </remarks>
    private async Task<MessageBatch> BuildInitialMessagesAsync(string? sessionId, string userInput, CancellationToken ct)
    {
        var messages = new List<ChatMessage>();

        if (_sessions is not null && sessionId is not null && _options.EnableSessionMemory)
        {
            var session = await _sessions.GetOrCreateAsync(sessionId, ct).ConfigureAwait(false);
            messages.AddRange(session.Messages);
        }

        var basePrompt = _options.SystemPrompt ?? _promptBuilder.BuildSystemPrompt(_tools.Definitions);
        var systemPrompt = ComposeSystemPrompt(basePrompt);

        // 会话里已保存的系统消息优先沿用，保证多轮之间系统提示词稳定。
        var systemMessage = messages.Find(m => m.Role == ChatRole.System)
            ?? ChatMessage.System(systemPrompt);

        if (!messages.Exists(m => m.Role == ChatRole.System))
        {
            messages.Insert(0, systemMessage);
        }

        // 本次新增的消息从用户输入开始。
        var appendedFrom = messages.Count;

        messages.Add(ChatMessage.User(userInput));

        return new MessageBatch(messages, appendedFrom, systemMessage);
    }

    /// <summary>
    /// 在基础系统提示词之前拼上智能体灵魂。
    /// </summary>
    /// <param name="basePrompt">基础系统提示词。</param>
    /// <returns>最终的系统提示词。</returns>
    /// <remarks>
    /// <para>灵魂与基础提示词是<b>正交</b>的两件事：基础提示词回答"怎么做事"，
    /// 灵魂回答"你是谁"。因此即使宿主用 <see cref="AgentOptions.SystemPrompt"/>
    /// 完全替换了基础提示词，灵魂依然生效——否则会出现"配了灵魂却毫无变化"的静默失败。</para>
    /// <para>没有灵魂时原样返回：未启用灵魂的场景不应有任何行为差异。</para>
    /// </remarks>
    private string ComposeSystemPrompt(string basePrompt)
    {
        var soul = _souls?.Current();

        if (soul is null)
        {
            return basePrompt;
        }

        // 灵魂必须前置：身份先于规则，模型才知道该以什么姿态执行后面的准则。
        var block = new SoulPromptBuilder()
            .WithIdentity(soul.Name)
            .WithDescription(soul.Description)
            .Build();

        return string.IsNullOrWhiteSpace(block) ? basePrompt : $"{block}\n\n{basePrompt}";
    }

    /// <summary>
    /// 推导下一步行动，并在可重试故障上重试。
    /// </summary>
    /// <remarks>
    /// 一旦已经把内容增量吐给调用方，就不再重试：
    /// 重试会让同一段内容被渲染两次，比直接失败更难理解。
    /// </remarks>
    private async Task<ReasoningStep> NextStepWithRetryAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        var emittedDelta = false;

        var context = new ReasoningContext
        {
            Messages = messages,
            Tools = _tools.Definitions,
            OnContentDelta = (delta, _) =>
            {
                emittedDelta = true;
                _trace.OnContentDelta(delta);
                return Task.CompletedTask;
            },
        };

        bool ShouldRetry(Exception exception) =>
            !emittedDelta &&
            exception is ModelInvocationException { StatusCode: null or 429 or >= 500 };

        try
        {
            return await _retryPolicy.ExecuteAsync(
                async token =>
                {
                    emittedDelta = false;
                    return await _strategy.NextStepAsync(context, token).ConfigureAwait(false);
                },
                ShouldRetry,
                ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 重试耗尽后的最终失败：写入轨迹后再上抛，让调用方看到真实原因。
            EmitEvent(new TraceEvent
            {
                Type = TraceEventType.Error,
                Timestamp = DateTimeOffset.UtcNow,
                ErrorName = ModelErrorNames.Classify(ex),
                ErrorReason = ex.Message,
                IsError = true,
            });

            throw;
        }
    }

    private void RecordReasoning(
        int iteration,
        ReasoningStep step,
        List<AgentStep> steps,
        DateTimeOffset startedAt,
        DateTimeOffset completedAt)
    {
        if (string.IsNullOrWhiteSpace(step.Thought))
        {
            return;
        }

        var traceStep = new AgentStep
        {
            Iteration = iteration,
            Phase = AgentStepPhase.Reasoning,
            Thought = step.Thought,
            Usage = step.Usage,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            Duration = step.Elapsed ?? completedAt - startedAt,
            Elapsed = step.Elapsed ?? completedAt - startedAt,
            TimeToFirstToken = step.TimeToFirstToken,
        };

        steps.Add(traceStep);
        _trace.OnStep(traceStep);
    }

    /// <summary>
    /// 记录一次模型调用的跨度事件。
    /// </summary>
    /// <remarks>
    /// 事件通道承载"模型调用花了多久、首字等了多久、用了多少 token"，
    /// 这些事实无法从单个阶段步骤里还原。
    /// </remarks>
    private void RecordModelCall(
        int iteration,
        ReasoningStep step,
        DateTimeOffset startedAt,
        DateTimeOffset completedAt)
    {
        var elapsed = step.Elapsed ?? completedAt - startedAt;

        EmitEvent(new TraceEvent
        {
            Type = TraceEventType.ModelCall,
            Timestamp = startedAt,
            Iteration = iteration,
            Name = step.ModelName,
            DurationMs = elapsed.TotalMilliseconds,
            TimeToFirstTokenMs = step.TimeToFirstToken?.TotalMilliseconds,
            Usage = step.Usage,
        });
    }

    private void RecordActions(int iteration, IReadOnlyList<ToolCall> toolCalls, List<AgentStep> steps)
    {
        var dispatchedAt = DateTimeOffset.UtcNow;

        foreach (var call in toolCalls)
        {
            var traceStep = new AgentStep
            {
                Iteration = iteration,
                Phase = AgentStepPhase.Action,
                ToolName = call.FunctionName,
                ArgumentsJson = call.ArgumentsJson,
                ToolCallId = call.Id,

                // 行动阶段一步对应一次工具调用，这里把该次调用一并记下，
                // 避免轨迹里出现“有工具名却查不到调用参数”的半截记录。
                ToolCalls = [call],
                StartedAt = dispatchedAt,
            };

            steps.Add(traceStep);
            _trace.OnStep(traceStep);

            EmitEvent(new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = dispatchedAt,
                Iteration = iteration,
                Name = call.FunctionName,
                ToolCallId = call.Id,
                ArgumentsJson = call.ArgumentsJson,
            });
        }
    }

    /// <summary>
    /// 把工具结果回填为消息并记录观测轨迹。
    /// </summary>
    /// <returns>本轮全部工具调用是否都失败。</returns>
    private bool AppendObservations(
        int iteration,
        IReadOnlyList<ToolCall> toolCalls,
        IReadOnlyList<ToolResult> results,
        List<ChatMessage> messages,
        List<AgentStep> steps)
    {
        var allFailed = results.Count > 0;

        for (var i = 0; i < results.Count; i++)
        {
            var result = results[i];
            var toolName = i < toolCalls.Count ? toolCalls[i].FunctionName : "unknown";
            var toolCallId = i < toolCalls.Count ? toolCalls[i].Id : result.ToolCallId;

            messages.Add(ChatMessage.Tool(result.ToolCallId, result.Content));

            var completedAt = DateTimeOffset.UtcNow;

            var traceStep = new AgentStep
            {
                Iteration = iteration,
                Phase = AgentStepPhase.Observation,
                ToolName = toolName,
                ToolCallId = toolCallId,
                Observation = result.Content,
                IsError = result.IsError,
                ErrorName = result.ErrorName,
                StartedAt = completedAt,
                CompletedAt = completedAt,
                Duration = result.Duration,
                Elapsed = result.Duration ?? TimeSpan.Zero,
                IsTruncated = result.IsTruncated,
                OutputLength = result.OutputLength,
            };

            steps.Add(traceStep);
            _trace.OnStep(traceStep);

            EmitEvent(new TraceEvent
            {
                Type = TraceEventType.ToolResult,
                Timestamp = completedAt,
                Iteration = iteration,
                Name = toolName,
                ToolCallId = toolCallId,
                Observation = result.Content,
                IsError = result.IsError,
                ErrorName = result.ErrorName,
                DurationMs = result.Duration?.TotalMilliseconds,
                IsTruncated = result.IsTruncated,
                OutputLength = result.OutputLength,
            });

            if (!result.IsError)
            {
                allFailed = false;
            }
        }

        return allFailed;
    }

    private async Task<AgentResult> CompleteAsync(
        string? sessionId,
        MessageBatch batch,
        List<AgentStep> steps,
        TokenUsageTotals usage,
        int iteration,
        string content,
        DateTimeOffset startedAt,
        DateTimeOffset completedAt,
        string terminationReason,
        string? modelName,
        CancellationToken ct)
    {
        var messages = batch.Messages;
        messages.Add(ChatMessage.Assistant(content));

        var totalUsage = usage.Build();
        var estimatedCost = _costEstimator?.Estimate(totalUsage, modelName);

        var traceStep = new AgentStep
        {
            Iteration = iteration,
            Phase = AgentStepPhase.FinalAnswer,
            FinalAnswer = content,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            Duration = completedAt - startedAt,
            Elapsed = completedAt - startedAt,
            Usage = totalUsage,
            TerminationReason = terminationReason,
            EstimatedCost = estimatedCost,
        };

        steps.Add(traceStep);
        _trace.OnStep(traceStep);

        EmitEvent(new TraceEvent
        {
            Type = TraceEventType.TurnEnd,
            Timestamp = completedAt,
            Iteration = iteration,
            Name = terminationReason,
            TerminationReason = terminationReason,
            FinalAnswer = content,
            Usage = totalUsage,
            EstimatedCost = estimatedCost,
            DurationMs = (completedAt - startedAt).TotalMilliseconds,
        });

        if (_sessions is not null && sessionId is not null && _options.EnableSessionMemory)
        {
            var appended = messages.Skip(batch.AppendedFrom).ToList();

            await _sessions
                .UpdateAsync(sessionId, session => AppendToSession(session, batch.SystemMessage, appended), ct)
                .ConfigureAwait(false);
        }

        await NotifyFinalAnswerAsync(content, ct).ConfigureAwait(false);

        return new AgentResult
        {
            Content = content,
            Steps = steps,
            Usage = totalUsage,
            Iterations = iteration + 1,
            SessionId = sessionId,
            EstimatedCost = estimatedCost,
        };
    }

    /// <summary>
    /// 把本次新增的消息追加到会话当前内容之后。
    /// </summary>
    /// <param name="session">会话当前快照（可能已被并发的其它任务更新过）。</param>
    /// <param name="systemMessage">本次使用的系统提示词消息。</param>
    /// <param name="appended">本次新增的消息。</param>
    /// <returns>合并后的会话快照。</returns>
    /// <remarks>
    /// 只追加、不覆盖：并发续接同一会话时，其它任务写入的消息必须保留。
    /// 系统提示词固定在首位：会话里已有则沿用，没有则补一条。
    /// </remarks>
    private static AgentSession AppendToSession(
        AgentSession session,
        ChatMessage systemMessage,
        IReadOnlyList<ChatMessage> appended)
    {
        var existing = session.Messages;

        var withSystem = existing.Any(m => m.Role == ChatRole.System)
            ? existing
            : [systemMessage, .. existing];

        return session with { Messages = [.. withSystem, .. appended] };
    }

    /// <summary>
    /// 安全地调用一个宿主钩子。
    /// </summary>
    /// <param name="notification">钩子调用。</param>
    /// <param name="description">钩子用途描述；用于日志定位。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    /// <remarks>
    /// 钩子是宿主代码：它的异常不应中断 Agent 主流程，
    /// 因此统一在这里捕获并降级为日志。
    /// </remarks>
    private async Task SafeNotifyAsync(Func<CancellationToken, Task> notification, string description, CancellationToken ct)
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
            _logger.LogWarning(ex, "{Description}钩子抛出异常。", description);
        }
    }

    /// <summary>
    /// 通知宿主钩子本轮推理已完成。
    /// </summary>
    private Task NotifyReasoningCompletedAsync(ReasoningStep step, CancellationToken ct) =>
        SafeNotifyAsync(
            token => _hooks.OnReasoningCompletedAsync(step.Thought ?? string.Empty, step.ToolCalls, token),
            "推理完成",
            ct);

    /// <summary>
    /// 通知宿主钩子任务即将终止。
    /// </summary>
    private Task NotifyTerminationAsync(string reason, CancellationToken ct) =>
        SafeNotifyAsync(token => _hooks.OnBeforeTerminationAsync(reason, token), "终止前", ct);

    /// <summary>
    /// 通知宿主钩子最终答案已产生。
    /// </summary>
    private Task NotifyFinalAnswerAsync(string answer, CancellationToken ct) =>
        SafeNotifyAsync(token => _hooks.OnFinalAnswerAsync(answer, token), "最终答案", ct);

    /// <summary>
    /// 向轨迹输出目标发送一条事件。
    /// </summary>
    /// <remarks>
    /// 轨迹是旁路能力：输出目标抛出的异常不能让 Agent 主流程失败，
    /// 因此这里兜住异常并降级为日志。
    /// </remarks>
    private void EmitEvent(TraceEvent traceEvent)
    {
        try
        {
            _trace.OnEvent(traceEvent);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "轨迹事件写入失败，事件类型 {EventType}。", traceEvent.Type);
        }
    }

    private CancellationTokenSource? CreateTimeBudget(CancellationToken ct)
    {
        if (_options.TaskTimeout <= TimeSpan.Zero)
        {
            return null;
        }

        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        source.CancelAfter(_options.TaskTimeout);
        return source;
    }

    /// <summary>
    /// 一次任务的消息装配结果。
    /// </summary>
    /// <param name="Messages">回喂模型的完整消息历史：会话历史 + 系统提示词 + 本次新增。</param>
    /// <param name="AppendedFrom">本次新增消息在 <paramref name="Messages"/> 中的起始下标。</param>
    /// <param name="SystemMessage">本次使用的系统提示词消息。</param>
    /// <remarks>
    /// 会话提交时只追加 <c>Messages[AppendedFrom..]</c>：
    /// 用本地全量消息覆盖会话，会把并发续接时其它任务写入的消息整段丢掉。
    /// </remarks>
    private sealed record MessageBatch(
        List<ChatMessage> Messages,
        int AppendedFrom,
        ChatMessage SystemMessage);
}
