using System.Diagnostics;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 负责解析并执行工具调用，把结果与失败统一转换为可回喂模型的观测。
/// </summary>
/// <remarks>
/// <para><b>设计意图：</b>工具失败不会终止 Agent 流程，而是被转换为
/// <see cref="ToolResult.IsError"/> 为 <see langword="true"/> 的结果回喂模型，
/// 让模型有机会根据错误信息自我纠正——这正是 ReAct 范式的自我纠正机制。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发执行多批工具调用。</para>
/// </remarks>
public sealed class ToolExecutor
{
    private readonly IToolRegistry _registry;
    private readonly ToolExecutionOptions _options;
    private readonly IAgentHooks _hooks;
    private readonly AgentHooksOptions _hooksOptions;
    private readonly IConfirmationProvider? _confirmation;
    private readonly IToolGrantStore? _grants;
    private readonly ILogger<ToolExecutor> _logger;

    /// <summary>
    /// 使用给定的注册表与执行参数初始化执行器。
    /// </summary>
    /// <param name="registry">工具注册表。</param>
    /// <param name="options">执行参数。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <param name="hooks">可选的生命周期钩子；为 <see langword="null"/> 时不做任何拦截。</param>
    /// <param name="hooksOptions">可选的钩子行为配置；为 <see langword="null"/> 时使用默认值。</param>
    /// <param name="confirmation">可选的人工确认器；为 <see langword="null"/> 时需要确认的工具一律被拒绝。</param>
    /// <param name="grants">可选的会话级授权记录；用于跳过已授权工具的重复确认。</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public ToolExecutor(
        IToolRegistry registry,
        ToolExecutionOptions options,
        ILogger<ToolExecutor>? logger = null,
        IAgentHooks? hooks = null,
        AgentHooksOptions? hooksOptions = null,
        IConfirmationProvider? confirmation = null,
        IToolGrantStore? grants = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(options);

        _registry = registry;
        _options = options;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ToolExecutor>.Instance;
        _hooks = hooks ?? NoOpAgentHooks.Instance;
        _hooksOptions = hooksOptions ?? new AgentHooksOptions();
        _confirmation = confirmation;
        _grants = grants;
    }

    /// <summary>
    /// 执行一批工具调用。
    /// </summary>
    /// <param name="calls">待执行的调用请求。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的执行。</param>
    /// <returns>与输入一一对应的执行结果；顺序与输入一致。</returns>
    /// <exception cref="OperationCanceledException">调用方取消时抛出。</exception>
    public Task<IReadOnlyList<ToolResult>> ExecuteAsync(
        IReadOnlyList<ToolCall> calls,
        CancellationToken ct = default) =>
        ExecuteAsync(calls, sessionId: null, ct);

    /// <summary>
    /// 在指定会话上下文中执行一批工具调用。
    /// </summary>
    /// <param name="calls">待执行的调用请求。</param>
    /// <param name="sessionId">会话标识；用于查询该会话内已授权的工具，可为 <see langword="null"/>。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的执行。</param>
    /// <returns>与输入一一对应的执行结果；顺序与输入一致。</returns>
    /// <exception cref="OperationCanceledException">调用方取消时抛出。</exception>
    public async Task<IReadOnlyList<ToolResult>> ExecuteAsync(
        IReadOnlyList<ToolCall> calls,
        string? sessionId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(calls);

        if (calls.Count == 0)
        {
            return [];
        }

        if (_options.AllowParallel && calls.Count > 1)
        {
            // 并行执行：每个调用各自持有独立的超时令牌源，
            // 单个工具失败不影响其它工具，超时也不会连带取消其它工具。
            var tasks = calls.Select(call => ExecuteOneAsync(call, sessionId, ct)).ToArray();
            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            return results;
        }

        var sequential = new List<ToolResult>(calls.Count);
        foreach (var call in calls)
        {
            sequential.Add(await ExecuteOneAsync(call, sessionId, ct).ConfigureAwait(false));
        }

        return sequential;
    }

    private async Task<ToolResult> ExecuteOneAsync(ToolCall call, string? sessionId, CancellationToken ct)
    {
        // 计时使用单调时钟：系统时间调整不会让耗时出现负值或跳变。
        var stopwatch = Stopwatch.StartNew();

        ITool tool;
        try
        {
            tool = _registry.Resolve(call.FunctionName);
        }
        catch (ToolNotFoundException ex)
        {
            _logger.LogWarning("工具 {ToolName} 不存在，转为错误观测回喂模型。", call.FunctionName);
            return Failure(call.Id, ToolErrorNames.NotFound, $"错误: {ex.Message}", stopwatch.Elapsed);
        }

        var allowed = await AllowAsync(call, ct).ConfigureAwait(false);

        if (!allowed)
        {
            _logger.LogWarning("工具 {ToolName} 的调用被宿主钩子拒绝。", call.FunctionName);
            return Failure(
                call.Id,
                ToolErrorNames.DeniedByHook,
                $"错误: 工具 {call.FunctionName} 的调用被宿主拒绝，未执行。",
                stopwatch.Elapsed);
        }

        var approval = await ApproveAsync(tool, call, sessionId, ct).ConfigureAwait(false);

        if (approval.Reason is { } reason)
        {
            _logger.LogWarning("工具 {ToolName} 的调用未获人工确认：{Reason}", call.FunctionName, reason);
            return Failure(
                call.Id,
                ToolErrorNames.DeniedByApproval,
                $"错误: 工具 {call.FunctionName} 的调用未获确认（{reason}），未执行。",
                stopwatch.Elapsed);
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(_options.Timeout);

        try
        {
            var result = await tool.ExecuteAsync(call, timeoutSource.Token).ConfigureAwait(false);

            var (content, isTruncated, originalLength) = Truncate(result.Content);

            var final = (result with { ToolCallId = call.Id }) with
            {
                Content = content,
                Duration = stopwatch.Elapsed,
                IsTruncated = isTruncated,
                OutputLength = originalLength,
            };

            await NotifyAfterToolCallAsync(call, final, ct).ConfigureAwait(false);

            return final;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 调用方主动取消属于正常的中止语义，不降级为错误观测。
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("工具 {ToolName} 执行超时。", call.FunctionName);
            return Failure(
                call.Id,
                ToolErrorNames.Timeout,
                $"错误: 工具 {call.FunctionName} 执行超时（{_options.Timeout.TotalSeconds:0.##} 秒）。",
                stopwatch.Elapsed);
        }
        catch (ToolExecutionException ex)
        {
            _logger.LogWarning(ex, "工具 {ToolName} 执行失败。", call.FunctionName);
            return Failure(
                call.Id,
                ToolErrorNames.Failed,
                $"错误: 工具 {call.FunctionName} 执行失败：{ex.Message}",
                stopwatch.Elapsed);
        }
        catch (Exception ex)
        {
            // 这里刻意兜住所有异常：工具内部的不预期错误同样不应终止整个 Agent 流程。
            _logger.LogError(ex, "工具 {ToolName} 执行出现未预期错误。", call.FunctionName);
            return Failure(
                call.Id,
                ToolErrorNames.Unexpected,
                $"错误: 工具 {call.FunctionName} 执行失败：{ex.Message}",
                stopwatch.Elapsed);
        }
    }

    /// <summary>
    /// 询问宿主钩子是否允许执行该次工具调用。
    /// </summary>
    /// <param name="call">待执行的调用。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>允许执行返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 钩子抛出的异常按配置决定放行还是拒绝：
    /// 默认放行（FailClosed=false），因为宿主代码的缺陷不应让 Agent 完全不可用；
    /// 需要"宁缺毋滥"的宿主可显式打开 FailClosed。
    /// </remarks>
    private async Task<bool> AllowAsync(ToolCall call, CancellationToken ct)
    {
        try
        {
            return await _hooks.OnBeforeToolCallAsync(call, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "工具 {ToolName} 的前置钩子抛出异常。", call.FunctionName);

            // FailClosed=true 表示"宁缺毋滥"：钩子异常时按拒绝处理。
            return !_hooksOptions.FailClosed;
        }
    }

    /// <summary>
    /// 通知宿主钩子工具调用已完成。
    /// </summary>
    private async Task NotifyAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct)
    {
        try
        {
            await _hooks.OnAfterToolCallAsync(call, result, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "工具 {ToolName} 的后置钩子抛出异常。", call.FunctionName);
        }
    }

    /// <summary>
    /// 判断该次工具调用是否需要人工确认，并在需要时征求确认。
    /// </summary>
    /// <param name="tool">将要执行的工具。</param>
    /// <param name="call">待执行的调用。</param>
    /// <param name="sessionId">会话标识；用于查询已授权的工具，可为 <see langword="null"/>。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>允许执行返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 只有风险等级高于只读的工具才需要确认；
    /// 未声明风险等级的工具按有副作用处理——宁可多问一次，也不放过未知工具。
    /// 没有配置确认器时一律拒绝：确认能力缺失不应等于默认放行。
    /// </remarks>
    private async Task<ApprovalDecision> ApproveAsync(ITool tool, ToolCall call, string? sessionId, CancellationToken ct)
    {
        if (!_options.RequireApproval)
        {
            return ApprovalDecision.Approved;
        }

        var risk = tool is IToolRiskMetadata metadata ? metadata.GetRisk(call) : ToolRisk.Mutating;

        if (risk == ToolRisk.ReadOnly)
        {
            return ApprovalDecision.Approved;
        }

        if (sessionId is not null && _grants is not null)
        {
            try
            {
                if (await _grants.IsGrantedAsync(sessionId, call.FunctionName, ct).ConfigureAwait(false))
                {
                    // 本会话已授权该工具：不必重复打扰用户。
                    return ApprovalDecision.Approved;
                }
            }
            catch (Exception ex)
            {
                // 授权记录读取失败不应阻断调用：退回正常的确认流程。
                _logger.LogWarning(ex, "读取会话 {SessionId} 的工具授权记录失败。", sessionId);
            }
        }

        if (_confirmation is null)
        {
            _logger.LogWarning("工具 {ToolName} 需要确认，但当前没有可用的确认器，按拒绝处理。", call.FunctionName);
            return ApprovalDecision.Denied("当前没有可用的确认器");
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(_options.ApprovalTimeout);

        try
        {
            var approved = await _confirmation.ConfirmAsync(call, timeoutSource.Token).ConfigureAwait(false);

            return approved ? ApprovalDecision.Approved : ApprovalDecision.Denied("已被拒绝");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("工具 {ToolName} 的确认等待超时，按拒绝处理。", call.FunctionName);
            return ApprovalDecision.Denied("确认等待超时");
        }
        catch (Exception ex)
        {
            // 确认器异常按拒绝处理：审批环节失效时必须"宁缺毋滥"。
            _logger.LogError(ex, "工具 {ToolName} 的确认过程出现异常，按拒绝处理。", call.FunctionName);
            return ApprovalDecision.Denied("确认过程出错");
        }
    }

    /// <summary>
    /// 人工确认的判定结果。
    /// </summary>
    /// <param name="Reason">被拒绝的原因；放行时为 <see langword="null"/>。</param>
    private readonly record struct ApprovalDecision(string? Reason)
    {
        /// <summary>
        /// 获取放行的判定结果。
        /// </summary>
        public static ApprovalDecision Approved => new(null);

        /// <summary>
        /// 构造一个带原因的拒绝结果。
        /// </summary>
        /// <param name="reason">拒绝原因。</param>
        /// <returns>拒绝结果。</returns>
        public static ApprovalDecision Denied(string reason) => new(reason);
    }

    /// <summary>
    /// 构造一条失败的工具结果，并附上执行耗时与错误身份。
    /// </summary>
    private static ToolResult Failure(string toolCallId, string errorName, string content, TimeSpan duration) =>
        ToolResult.Failure(toolCallId, content) with
        {
            ErrorName = errorName,
            Duration = duration,
        };

    /// <summary>
    /// 截断过长的工具输出。
    /// </summary>
    /// <param name="content">原始输出。</param>
    /// <returns>截断后的内容、是否发生截断与截断前的原始长度。</returns>
    /// <remarks>
    /// 截断是必要的：工具可能返回整份文件或超长网页，
    /// 直接回填会迅速耗尽上下文窗口，也会把敏感内容写进轨迹。
    /// 同时记录原始长度，排查时才能知道内容被裁掉了多少。
    /// </remarks>
    private (string Content, bool IsTruncated, int? OriginalLength) Truncate(string content)
    {
        if (content.Length <= _options.MaxOutputChars)
        {
            return (content, false, null);
        }

        var suffix = $"\n...[输出已截断，原始长度 {content.Length} 字符]";
        var keep = Math.Max(0, _options.MaxOutputChars - suffix.Length);
        return (string.Concat(content.AsSpan(0, keep), suffix), true, content.Length);
    }
}
