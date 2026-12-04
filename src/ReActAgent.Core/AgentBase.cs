using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;

namespace ReActAgent.Core;

/// <summary>
/// Agent 范式的公共基类。
/// </summary>
/// <remarks>
/// <para>提供与推理范式无关的执行骨架：任务预算、会话读写、消息装配、
/// 上下文裁剪、结果组装、轨迹发射、钩子通知与重试包装。</para>
/// <para>范式特有的部分（推理循环、终止判定、工具执行）由子类实现。</para>
/// <para><b>派生类约定：</b></para>
/// <list type="number">
/// <item>RunAsync 与 ResumeAsync 必须经 <see cref="ExecuteTaskAsync"/> 进入：时间预算与超时映射由它负责。</item>
/// <item>消息历史只经 <see cref="PrepareScopeAsync"/> 获得；本次新增的消息经 <see cref="AppendMessage"/> 追加。</item>
/// <item>会话写入必须调用 <see cref="CommitSessionAsync"/>，不要绕过它直接写存储。</item>
/// <item>送模型的消息视图必须经 <see cref="TrimContext"/> 裁剪。</item>
/// <item>结果用 <see cref="BuildResult"/> 组装，费用估算由它按模型名完成。</item>
/// </list>
/// <para>线程安全：基类无可变状态；同一会话的并发续接由 <see cref="ISessionStore"/> 保证。</para>
/// </remarks>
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
    /// <param name="sessions">会话存储；为 <see langword="null"/> 时不启用会话记忆。</param>
    /// <param name="collaborators">可选协作者（人设来源、生命周期钩子、费用估算器）。</param>
    /// <param name="trace">轨迹输出目标。</param>
    /// <param name="logger">日志记录器。</param>
    /// <exception cref="ArgumentNullException">必填参数为 <see langword="null"/> 时抛出。</exception>
    protected AgentBase(
        AgentOptions options,
        IToolRegistry tools,
        IPromptBuilder promptBuilder,
        IRetryPolicy retryPolicy,
        ISessionStore? sessions = null,
        AgentCollaborators? collaborators = null,
        ITraceSink? trace = null,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(promptBuilder);
        ArgumentNullException.ThrowIfNull(retryPolicy);

        Options = options;
        Tools = tools;
        PromptBuilder = promptBuilder;
        Sessions = sessions;
        Souls = collaborators?.Souls;
        Trace = trace ?? NullTraceSink.Instance;
        Hooks = collaborators?.Hooks ?? NoOpAgentHooks.Instance;
        CostEstimator = collaborators?.CostEstimator;
        Logger = logger ?? NullLogger.Instance;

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
    protected CostEstimator? CostEstimator { get; }

    /// <summary>
    /// 获取日志记录器。
    /// </summary>
    protected ILogger Logger { get; }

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
    /// 执行一次任务：建立时间预算、装配消息、调用范式实现。
    /// </summary>
    /// <param name="sessionId">会话标识；为 <see langword="null"/> 时不启用会话记忆。</param>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="core">范式实现，接收装配好的消息并返回任务结果。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>任务结果。</returns>
    /// <exception cref="AgentTimeoutException">任务超出 <see cref="AgentOptions.TaskTimeout"/> 时间预算时抛出。</exception>
    protected async Task<AgentResult> ExecuteTaskAsync(
        string? sessionId,
        string userInput,
        Func<AgentRunContext, CancellationToken, Task<AgentResult>> core,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userInput);
        ArgumentNullException.ThrowIfNull(core);

        using var budget = CreateTimeBudget(ct);
        var token = budget?.Token ?? ct;

        try
        {
            var scope = await PrepareScopeAsync(sessionId, userInput, token).ConfigureAwait(false);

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
    /// <returns>本次任务的消息范围。</returns>
    protected async Task<AgentRunContext> PrepareScopeAsync(
        string? sessionId,
        string userInput,
        CancellationToken ct = default)
    {
        var messages = new List<ChatMessage>();

        if (Sessions is not null && sessionId is not null && Options.EnableSessionMemory)
        {
            var session = await Sessions.GetOrCreateAsync(sessionId, ct).ConfigureAwait(false);
            messages.AddRange(session.Messages);
        }

        var systemMessage = messages.Find(m => m.Role == ChatRole.System)
            ?? ChatMessage.System(ComposeSystemPrompt());

        if (!messages.Exists(m => m.Role == ChatRole.System))
        {
            messages.Insert(0, systemMessage);
        }

        var appendedFrom = messages.Count;

        messages.Add(ChatMessage.User(userInput));

        return new AgentRunContext(sessionId, messages, appendedFrom, systemMessage);
    }

    /// <summary>
    /// 追加一条本次任务新增的消息。
    /// </summary>
    /// <param name="scope">本次任务的消息范围。</param>
    /// <param name="message">要追加的消息。</param>
    /// <remarks>
    /// 消息历史由基类持有：派生类只经此入口追加，避免直接改动基类拥有的集合。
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

        var appended = scope.Messages.Skip(scope.AppendedFrom).ToList();

        await Sessions
            .UpdateAsync(scope.SessionId, session => MergeSession(session, scope.SystemMessage, appended), ct)
            .ConfigureAwait(false);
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
        string? modelName) => new()
        {
            Content = content,
            Steps = steps,
            Usage = usage,
            Iterations = iterations,
            SessionId = sessionId,
            EstimatedCost = CostEstimator?.Estimate(usage, modelName),
        };

    /// <summary>
    /// 按字符预算裁剪送往模型的消息视图。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <returns>裁剪后的消息视图。</returns>
    protected IReadOnlyList<ChatMessage> TrimContext(IReadOnlyList<ChatMessage> messages) =>
        ContextTrimmer.Trim(messages, Options.MaxContextChars);

    /// <summary>
    /// 发送一条轨迹事件。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    protected void EmitEvent(TraceEvent traceEvent)
    {
        try
        {
            Trace.OnEvent(traceEvent);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "轨迹事件写入失败，事件类型 {EventType}。", traceEvent.Type);
        }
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
        CancellationToken ct = default) =>
        SafeNotifyAsync(
            token => Hooks.OnReasoningCompletedAsync(thought ?? string.Empty, toolCalls, token),
            "推理完成",
            ct);

    /// <summary>
    /// 通知宿主钩子任务即将终止。
    /// </summary>
    /// <param name="reason">终止原因标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    protected Task NotifyTerminationAsync(string reason, CancellationToken ct = default) =>
        SafeNotifyAsync(token => Hooks.OnBeforeTerminationAsync(reason, token), "终止前", ct);

    /// <summary>
    /// 通知宿主钩子最终答案已产生。
    /// </summary>
    /// <param name="answer">最终答案文本。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    protected Task NotifyFinalAnswerAsync(string answer, CancellationToken ct = default) =>
        SafeNotifyAsync(token => Hooks.OnFinalAnswerAsync(answer, token), "最终答案", ct);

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
                IsError = true,
            });

            throw;
        }
    }

    /// <summary>
    /// 本次任务的消息上下文。
    /// </summary>
    /// <remarks>
    /// 消息历史由上下文内部持有，对外只读暴露；
    /// 追加消息经 <see cref="AppendMessage"/> 进行。
    /// </remarks>
    protected sealed class AgentRunContext
    {
        private readonly List<ChatMessage> _messages;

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
        public string? SessionId { get; }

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
        /// 追加一条本次新增的消息。
        /// </summary>
        /// <param name="message">要追加的消息。</param>
        internal void Append(ChatMessage message) => _messages.Add(message);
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
    /// <returns>合并后的会话快照。</returns>
    protected static AgentSession MergeSession(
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
