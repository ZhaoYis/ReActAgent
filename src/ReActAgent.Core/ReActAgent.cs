using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Termination;
namespace ReActAgent.Core;

/// <summary>
/// 驱动"推理—行动—观测"循环的通用 ReAct 智能体。
/// </summary>
public sealed class ReActAgent : AgentBase
{
    private readonly IReasoningStrategy _strategy;
    private readonly ITerminationStrategy _termination;
    private readonly IToolExecutor _executor;

    /// <summary>
    /// 使用给定的协作对象初始化智能体。
    /// </summary>
    /// <param name="strategyFactory">推理策略工厂；按运行参数中的推理模式取策略。</param>
    /// <param name="tools">工具注册表。</param>
    /// <param name="termination">终止策略。</param>
    /// <param name="executor">工具执行器。</param>
    /// <param name="promptBuilder">系统提示词构建器。</param>
    /// <param name="retryPolicy">模型调用重试策略。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="trace">可选的轨迹输出目标。</param>
    /// <param name="sessions">可选的会话存储；为 <see langword="null"/> 时不启用会话记忆。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <param name="hooks">生命周期钩子；为 <see langword="null"/> 时不做任何拦截。</param>
    /// <param name="costEstimator">费用估算器；为 <see langword="null"/> 时不给出费用估算。</param>
    /// <param name="souls">人设来源；为 <see langword="null"/> 时系统提示词不含人设。</param>
    /// <param name="inputGuardrails">输入侧护栏；为空时不检查用户输入。</param>
    /// <param name="outputGuardrails">输出侧护栏；为空时不检查模型输出。</param>
    /// <param name="requestTrace">
    /// 请求级轨迹出口；为 <see langword="null"/> 时不启用请求级出口。
    /// 非空时本实例的轨迹先经该出口转发：全局出口照常收到，另可挂载仅对本次请求有效的出口。
    /// </param>
    /// <exception cref="ArgumentNullException">必填参数为 <see langword="null"/> 时抛出。</exception>
    public ReActAgent(
        IReasoningStrategyFactory strategyFactory,
        IToolRegistry tools,
        ITerminationStrategy termination,
        IToolExecutor executor,
        IPromptBuilder promptBuilder,
        IRetryPolicy retryPolicy,
        IOptions<AgentOptions> options,
        ITraceSink? trace = null,
        ISessionStore? sessions = null,
        ILogger<ReActAgent>? logger = null,
        IAgentHooks? hooks = null,
        ICostEstimator? costEstimator = null,
        ISoulProvider? souls = null,
        IEnumerable<IInputGuardrail>? inputGuardrails = null,
        IEnumerable<IOutputGuardrail>? outputGuardrails = null,
        IRequestTraceSink? requestTrace = null)
        : base(
            options,
            tools,
            promptBuilder,
            retryPolicy,
            sessions,
            trace,
            logger,
            hooks,
            costEstimator,
            souls,
            inputGuardrails,
            outputGuardrails,
            requestTrace)
    {
        ArgumentNullException.ThrowIfNull(strategyFactory);
        ArgumentNullException.ThrowIfNull(termination);
        ArgumentNullException.ThrowIfNull(executor);

        // 推理模式在进程生命周期内不变，策略在构造时定下即可。
        _strategy = strategyFactory.Create(options.Value.Mode);
        _termination = termination;
        _executor = executor;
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
    public override Task<AgentResult> RunAsync(string userInput, CancellationToken ct = default) =>
        ExecuteTaskAsync(sessionId: null, userInput, ExecuteLoopAsync, ct);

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
    public override Task<AgentResult> ResumeAsync(string sessionId, string userInput, CancellationToken ct = default) =>
        ExecuteTaskAsync(sessionId, userInput, ExecuteLoopAsync, ct);

    /// <summary>
    /// 按用户提交的结构化决定恢复挂起会话。
    /// </summary>
    /// <param name="sessionId">挂起会话的标识。</param>
    /// <param name="decision">与当前待处理交互匹配的用户决策。</param>
    /// <param name="ct">用于中止恢复任务的取消令牌。</param>
    /// <returns>恢复后的执行结果。</returns>
    public override Task<AgentResult> ResumeWithDecisionAsync(
        string sessionId,
        PendingInteractionDecision decision,
        CancellationToken ct = default) =>
        ExecuteTaskAsync(sessionId, decision.Value, ExecuteLoopAsync, ct, decision);

    private async Task<AgentResult> ExecuteLoopAsync(AgentRunContext scope, CancellationToken token)
    {
        var sessionId = scope.SessionId;
        var messages = scope.Messages;

        var steps = new List<AgentStep>();
        var usage = new TokenUsageTotals();
        var consecutiveErrors = 0;

        // 记录本次执行使用的模型名，用于费用估算。
        string? modelName = null;

        var turnStartedAt = DateTimeOffset.UtcNow;
        EmitEvent(new TraceEvent
        {
            Type = TraceEventType.TurnStart,
            Timestamp = turnStartedAt,
        });

        if (scope.ResumedPendingInteraction?.Kind == PendingInteractionKind.Approval
            && scope.ResumedPendingCall is { } approvedCall)
        {
            var result = string.Equals(scope.InteractionDecision?.Value, "approve", StringComparison.Ordinal)
                ? await _executor.ExecuteApprovedAsync(approvedCall, sessionId!, token).ConfigureAwait(false)
                : ToolResult.Failure(approvedCall.Id, $"用户拒绝执行工具 {approvedCall.FunctionName}。") with
                {
                    ErrorName = ToolErrorNames.DeniedByApproval,
                };

            AppendObservations(0, [approvedCall], [result], scope, steps);
        }

        for (var iteration = 0; iteration < Options.MaxIterations; iteration++)
        {
            var modelStartedAt = DateTimeOffset.UtcNow;

            var requestMessages = TrimContext(messages);

            var step = await NextStepWithRetryAsync(requestMessages, token).ConfigureAwait(false);
            var modelCompletedAt = DateTimeOffset.UtcNow;

            usage.Add(step.Usage);
            modelName ??= string.IsNullOrWhiteSpace(step.ModelName) ? null : step.ModelName;
            RecordModelCall(iteration, step, modelStartedAt, modelCompletedAt);
            await NotifyReasoningCompletedAsync(step.Thought, step.ToolCalls, token).ConfigureAwait(false);

            if (step.Kind == ReasoningStepKind.FinalAnswer)
            {
                // 终止原因以终止策略的判定为准。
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
                    scope,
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
                // 模型未给出可解析的行动时，回填一条格式纠正提示。
                Logger.LogDebug("第 {Iteration} 轮未能解析出行动或答案，回填格式纠正提示。", iteration);
                AppendMessage(scope, ChatMessage.User(
                    "[系统提示] 上一条回复未能被解析为可执行的行动或最终答案。"
                    + "请严格按约定格式回复：需要调用工具时输出 Action 与 Action Input；信息足够时直接输出 Final Answer。"));
                continue;
            }

            RecordReasoning(iteration, step, steps, modelStartedAt, modelCompletedAt);

            AppendMessage(scope, ChatMessage.Assistant(step.Thought ?? string.Empty, step.ToolCalls));
            RecordActions(iteration, step.ToolCalls, steps);

            var results = await _executor.ExecuteAsync(step.ToolCalls, sessionId, token).ConfigureAwait(false);

            // 工具需要人工输入时挂起：等待中的那次调用没有结果，不能继续推理。
            if (TryFindPendingInteraction(step.ToolCalls, results, out var pendingCall, out var interaction))
            {
                // 挂起必须可恢复：没有会话就没有地方存放挂起状态。
                // 因此在挂起时补建一个会话，把本轮历史与挂起信息一起落盘。
                await EnsureResumableSessionAsync(scope, token).ConfigureAwait(false);
                if (scope.SessionId is null)
                {
                    throw new InvalidOperationException("当前未启用会话存储，无法安全挂起等待用户决策。");
                }

                scope.SessionState = AgentSessionState.Suspended;
                scope.PendingToolCall = pendingCall;
                scope.PendingInteraction = interaction;

                AppendObservations(iteration, step.ToolCalls, results, scope, steps, pendingCall.Id);
                await CommitSessionAsync(scope, token).ConfigureAwait(false);

                Logger.LogInformation("任务因等待用户交互而挂起：{Prompt}", interaction.Prompt);

                var suspendedUsage = usage.Build();

                return new AgentResult
                {
                    Content = interaction.Prompt,
                    Steps = steps,
                    Usage = suspendedUsage,
                    Iterations = iteration + 1,
                    SessionId = scope.SessionId,
                    EstimatedCost = CostEstimator?.Estimate(suspendedUsage, modelName),
                    State = AgentRunState.Suspended,
                    PendingQuestion = interaction.Prompt,
                    PendingInteraction = interaction,
                };
            }

            var allFailed = AppendObservations(iteration, step.ToolCalls, results, scope, steps);

            // 工具要求转交：观测照常回填（保持工具调用与结果的配对），但本轮到此结束。
            var handoff = results.FirstOrDefault(r => r.HandoffTarget is not null);

            if (handoff is not null)
            {
                await NotifyTerminationAsync(TerminationReason.Handoff.ToWireName(), token).ConfigureAwait(false);

                // 观测已成对回填，提交不会破坏协议配对关系。
                // 不提交的话，转交这一轮在会话历史里会凭空消失，
                // 接手的代理看到的历史缺了一轮。
                await CommitSessionAsync(scope, token).ConfigureAwait(false);

                var handoffUsage = usage.Build();

                Logger.LogInformation("任务转交给代理 {Target}。", handoff.HandoffTarget);

                return new AgentResult
                {
                    Content = handoff.Content,
                    Steps = steps,
                    Usage = handoffUsage,
                    Iterations = iteration + 1,
                    SessionId = scope.SessionId,
                    EstimatedCost = CostEstimator?.Estimate(handoffUsage, modelName),
                    HandoffTarget = handoff.HandoffTarget,
                };
            }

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
                    // 迭代上限以异常收敛，异常中携带已产生的轨迹。
                    break;
                }

                Logger.LogInformation("ReAct 循环因 {Reason} 提前终止：{Detail}", decision.Reason, decision.Detail);

                await NotifyTerminationAsync(decision.Reason.ToWireName(), token).ConfigureAwait(false);

                var lastObservation = results.Count > 0 ? results[^1].Content : "Agent 已停止执行。";
                var completedAt = DateTimeOffset.UtcNow;
                return await CompleteAsync(
                    scope,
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

        // 迭代上限以异常收敛，但已产生的对话仍要落盘：
        // 否则用户这一轮的输入与中间过程在会话里凭空消失。
        await CommitSessionAsync(scope, token).ConfigureAwait(false);

        throw new MaxIterationsExceededException(Options.MaxIterations, steps);
    }

    /// <summary>
    /// 推导下一步行动，并在可重试故障上重试。
    /// </summary>
    /// <remarks>
    /// 已经输出内容增量后不再重试。
    /// </remarks>
    private async Task<ReasoningStep> NextStepWithRetryAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        var emittedDelta = false;

        var context = new ReasoningContext
        {
            Messages = messages,
            Tools = Tools.Definitions,
            OnContentDelta = (delta, _) =>
            {
                emittedDelta = true;
                Trace.OnContentDelta(delta);
                return Task.CompletedTask;
            },
        };

        bool ShouldRetry(Exception exception) =>
            !emittedDelta &&
            exception is ModelInvocationException { StatusCode: null or 429 or >= 500 };

        return await ExecuteWithRetryAsync(
            async token =>
            {
                emittedDelta = false;
                return await _strategy.NextStepAsync(context, token).ConfigureAwait(false);
            },
            ShouldRetry,
            ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 确保挂起时有会话可落盘。
    /// </summary>
    /// <param name="scope">本次任务的消息范围。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步操作的任务。</returns>
    /// <remarks>
    /// 挂起状态只存在于会话里：没有会话时挂起信息无处存放，任务将无法恢复。
    /// 因此这里在必要时补建一个会话，并把标识回写到上下文，
    /// 宿主可据此用 <c>ResumeAsync</c> 续跑。
    /// </remarks>
    private async Task EnsureResumableSessionAsync(AgentRunContext scope, CancellationToken ct)
    {
        if (scope.SessionId is not null || Sessions is null || !Options.EnableSessionMemory)
        {
            return;
        }

        var generated = $"suspended-{Guid.NewGuid():N}";

        await Sessions.GetOrCreateAsync(generated, ct).ConfigureAwait(false);

        scope.SessionId = generated;
    }

    /// <summary>
    /// 判断某次工具调用的观测是否只在本次任务内有效。
    /// </summary>
    /// <param name="toolName">工具名。</param>
    /// <returns>是临时观测返回 <see langword="true"/>。</returns>
    private bool KeepsObservationTransient(string toolName)
    {
        try
        {
            return Tools.Resolve(toolName) is ITransientObservationTool { KeepsObservationTransient: true };
        }
        catch (ToolNotFoundException)
        {
            // 工具已被移除：按普通观测处理。
            return false;
        }
    }

    /// <summary>
    /// 生成临时观测在会话历史中的占位说明。
    /// </summary>
    /// <param name="content">完整观测内容。</param>
    /// <returns>占位说明文本。</returns>
    private static string DescribeTransient(string content) =>
        $"（临时观测未写入会话历史，共 {content.Length} 字符；如需再次查看请重新调用该工具。）";

    /// <summary>
    /// 找出本轮中等待用户处理的工具调用。
    /// </summary>
    /// <param name="toolCalls">本轮的工具调用集合。</param>
    /// <param name="results">本轮的工具执行结果。</param>
    /// <param name="pendingCall">找到时输出等待中的工具调用。</param>
    /// <param name="interaction">找到时输出待处理交互。</param>
    /// <returns>存在等待用户处理的调用时返回 <see langword="true"/>。</returns>
    private static bool TryFindPendingInteraction(
        IReadOnlyList<ToolCall> toolCalls,
        IReadOnlyList<ToolResult> results,
        out ToolCall pendingCall,
        out PendingInteraction interaction)
    {
        for (var i = 0; i < results.Count; i++)
        {
            var result = results[i];
            var kind = result.ErrorName switch
            {
                ToolErrorNames.UserInputRequired when result.PendingOptions.Count > 0 => PendingInteractionKind.Choice,
                ToolErrorNames.UserInputRequired => PendingInteractionKind.Question,
                ToolErrorNames.ApprovalRequired => PendingInteractionKind.Approval,
                _ => (PendingInteractionKind?)null,
            };

            if (kind is null)
            {
                continue;
            }

            var call = i < toolCalls.Count
                ? toolCalls[i]
                : new ToolCall { Id = result.ToolCallId, FunctionName = "unknown", ArgumentsJson = "{}" };
            var options = kind == PendingInteractionKind.Approval
                ? new[]
                {
                    new PendingInteractionOption { Value = "approve", Label = "允许执行" },
                    new PendingInteractionOption { Value = "reject", Label = "拒绝" },
                }
                : result.PendingOptions;
            var prompt = kind == PendingInteractionKind.Approval
                ? $"是否允许执行工具“{call.FunctionName}”？"
                : result.Content;

            pendingCall = call;
            interaction = new PendingInteraction
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = kind.Value,
                Prompt = prompt,
                Options = options,
                ToolName = kind == PendingInteractionKind.Approval ? call.FunctionName : null,
                ArgumentsJson = kind == PendingInteractionKind.Approval ? call.ArgumentsJson : null,
            };
            return true;
        }

        pendingCall = new ToolCall { Id = string.Empty, FunctionName = string.Empty, ArgumentsJson = "{}" };
        interaction = new PendingInteraction
        {
            Id = string.Empty,
            Kind = PendingInteractionKind.Question,
            Prompt = string.Empty,
        };
        return false;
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
        EmitStep(traceStep);
    }

    /// <summary>
    /// 记录一次模型调用的跨度事件。
    /// </summary>
    /// <remarks>
    /// 记录模型调用的耗时、首字延迟与 token 用量。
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

                // 行动阶段记录本次工具调用及其参数。
                ToolCalls = [call],
                StartedAt = dispatchedAt,
            };

            steps.Add(traceStep);
            EmitStep(traceStep);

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
        AgentRunContext scope,
        List<AgentStep> steps,
        string? skipToolCallId = null)
    {
        var allFailed = results.Count > 0;

        for (var i = 0; i < results.Count; i++)
        {
            var result = results[i];
            var toolName = i < toolCalls.Count ? toolCalls[i].FunctionName : "unknown";
            var toolCallId = i < toolCalls.Count ? toolCalls[i].Id : result.ToolCallId;

            // 等待人工输入的那次调用不写入观测：它的结果要等人工回答后才产生。
            // 提前写入会让会话里出现两条同 id 的工具消息。
            if (skipToolCallId is not null && string.Equals(toolCallId, skipToolCallId, StringComparison.Ordinal))
            {
                continue;
            }

            if (KeepsObservationTransient(toolName))
            {
                // 临时观测：本次任务内保留完整内容，写入会话历史时只留占位说明。
                // 占位说明仍属于同一条工具结果消息，工具调用与结果的配对不受影响。
                scope.AppendTransient(
                    ChatMessage.Tool(result.ToolCallId, result.Content),
                    ChatMessage.Tool(result.ToolCallId, DescribeTransient(result.Content)));
            }
            else
            {
                AppendMessage(scope, ChatMessage.Tool(result.ToolCallId, result.Content));
            }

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
            EmitStep(traceStep);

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

    /// <summary>
    /// 组装最终答案、记录收尾轨迹并提交会话。
    /// </summary>
    private async Task<AgentResult> CompleteAsync(
        AgentRunContext scope,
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
        // 输出策略在写入会话与轨迹之前生效：
        // 被拒绝的答案既不落盘也不出现在轨迹里。
        var safeContent = await ApplyOutputPoliciesAsync(content, ct).ConfigureAwait(false);

        AppendMessage(scope, ChatMessage.Assistant(safeContent));

        var totalUsage = usage.Build();
        var estimatedCost = CostEstimator?.Estimate(totalUsage, modelName);

        var traceStep = new AgentStep
        {
            Iteration = iteration,
            Phase = AgentStepPhase.FinalAnswer,
            FinalAnswer = safeContent,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            Duration = completedAt - startedAt,
            Elapsed = completedAt - startedAt,
            Usage = totalUsage,
            TerminationReason = terminationReason,
            EstimatedCost = estimatedCost,
        };

        steps.Add(traceStep);
        EmitStep(traceStep);

        EmitEvent(new TraceEvent
        {
            Type = TraceEventType.TurnEnd,
            Timestamp = completedAt,
            Iteration = iteration,
            Name = terminationReason,
            TerminationReason = terminationReason,
            FinalAnswer = safeContent,
            Usage = totalUsage,
            EstimatedCost = estimatedCost,
            DurationMs = (completedAt - startedAt).TotalMilliseconds,
        });

        await CommitSessionAsync(scope, ct).ConfigureAwait(false);

        await NotifyFinalAnswerAsync(safeContent, ct).ConfigureAwait(false);

        return BuildResult(safeContent, steps, totalUsage, iteration + 1, scope.SessionId, modelName);
    }
}
