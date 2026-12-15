using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 判定一次工具调用是否允许执行。
/// </summary>
public sealed class ToolCallGuard : IToolCallGuard
{
    private readonly IAgentHooks _hooks;
    private readonly AgentHooksOptions _hooksOptions;
    private readonly IConfirmationProvider? _confirmation;
    private readonly IToolGrantStore? _grants;
    private readonly ToolApprovalOptions _approvalOptions;
    private readonly ILogger _logger;

    /// <summary>
    /// 使用给定的钩子、确认器、授权记录与审批配置初始化判定器。
    /// </summary>
    /// <param name="hooks">生命周期钩子；为 <see langword="null"/> 时使用空实现。</param>
    /// <param name="hooksOptions">钩子的异常处理策略；为 <see langword="null"/> 时使用默认值。</param>
    /// <param name="confirmation">人工确认器；为 <see langword="null"/> 时按审批配置拒绝或挂起。</param>
    /// <param name="grants">会话级授权记录；为 <see langword="null"/> 时不跳过重复确认。</param>
    /// <param name="approvalOptions">审批策略配置；为 <see langword="null"/> 时使用默认值。</param>
    /// <param name="logger">可选的日志记录器。</param>
    public ToolCallGuard(
        IAgentHooks? hooks,
        IOptions<AgentHooksOptions>? hooksOptions,
        IConfirmationProvider? confirmation,
        IToolGrantStore? grants,
        IOptions<ToolApprovalOptions>? approvalOptions,
        ILogger? logger = null)
    {
        _hooks = hooks ?? NoOpAgentHooks.Instance;
        _hooksOptions = hooksOptions?.Value ?? new AgentHooksOptions();
        _confirmation = confirmation;
        _grants = grants;
        _approvalOptions = approvalOptions?.Value ?? new ToolApprovalOptions();
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    }

    /// <summary>
    /// 判断一次工具调用是否允许执行。
    /// </summary>
    /// <param name="tool">将要执行的工具。</param>
    /// <param name="call">待执行的调用。</param>
    /// <param name="sessionId">会话标识；用于查询已授权的工具，可为 <see langword="null"/>。</param>
    /// <param name="approvalGranted">当前挂起调用已通过用户明确批准时为 <see langword="true"/>。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>允许执行返回判定结果；被拒绝时携带原因。</returns>
    public async Task<GuardDecision> EvaluateAsync(
        ITool tool,
        ToolCall call,
        string? sessionId,
        bool approvalGranted,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(call);

        if (!await AllowByHooksAsync(call, ct).ConfigureAwait(false))
        {
            return GuardDecision.Denied(ToolErrorNames.DeniedByHook, "被宿主钩子拒绝");
        }

        return await ApproveAsync(tool, call, sessionId, approvalGranted, ct).ConfigureAwait(false);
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
    private async Task<bool> AllowByHooksAsync(ToolCall call, CancellationToken ct)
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
    /// <param name="call">已执行的调用。</param>
    /// <param name="result">工具执行结果（已按上限截断）。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    public async Task NotifyAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct)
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
    /// <param name="approvalGranted">当前挂起调用已通过用户明确批准时为 <see langword="true"/>。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>允许执行返回判定结果；被拒绝时携带原因。</returns>
    /// <remarks>
    /// 只有风险等级高于只读的工具才需要确认；
    /// 未声明风险等级的工具按有副作用处理——宁可多问一次，也不放过未知工具。
    /// 没有确认器时按审批配置挂起等待 HTTP 决策，或拒绝执行。
    /// </remarks>
    private async Task<GuardDecision> ApproveAsync(
        ITool tool,
        ToolCall call,
        string? sessionId,
        bool approvalGranted,
        CancellationToken ct)
    {
        if (approvalGranted)
        {
            return GuardDecision.Allowed;
        }

        if (!_approvalOptions.RequireApproval)
        {
            return GuardDecision.Allowed;
        }

        var risk = tool is IToolRiskMetadata metadata ? metadata.GetRisk(call) : ToolRisk.Mutating;

        if (risk == ToolRisk.ReadOnly)
        {
            return GuardDecision.Allowed;
        }

        if (sessionId is not null && _grants is not null)
        {
            try
            {
                if (await _grants.IsGrantedAsync(sessionId, call.FunctionName, ct).ConfigureAwait(false))
                {
                    // 本会话已授权该工具：不必重复打扰用户。
                    return GuardDecision.Allowed;
                }
            }
            catch (Exception ex)
            {
                // 授权记录读取失败不应阻断调用：退回正常的确认流程。
                _logger.LogWarning(ex, "读取会话 {SessionId} 的工具授权记录失败。", sessionId);
            }
        }

        if (_confirmation is null or DenyByDefaultConfirmationProvider)
        {
            if (_approvalOptions.SuspendForApproval)
            {
                return GuardDecision.Denied(ToolErrorNames.ApprovalRequired, "等待用户授权");
            }

            _logger.LogWarning("工具 {ToolName} 需要确认，但当前没有可用的确认器，按拒绝处理。", call.FunctionName);
            return GuardDecision.Denied(ToolErrorNames.DeniedByApproval, "当前没有可用的确认器");
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(_approvalOptions.ApprovalTimeout);

        try
        {
            var approved = await _confirmation.ConfirmAsync(call, timeoutSource.Token).ConfigureAwait(false);

            return approved ? GuardDecision.Allowed : GuardDecision.Denied(ToolErrorNames.DeniedByApproval, "已被拒绝");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("工具 {ToolName} 的确认等待超时，按拒绝处理。", call.FunctionName);
            return GuardDecision.Denied(ToolErrorNames.DeniedByApproval, "确认等待超时");
        }
        catch (Exception ex)
        {
            // 确认器异常按拒绝处理：审批环节失效时必须"宁缺毋滥"。
            _logger.LogError(ex, "工具 {ToolName} 的确认过程出现异常，按拒绝处理。", call.FunctionName);
            return GuardDecision.Denied(ToolErrorNames.DeniedByApproval, "确认过程出错");
        }
    }
}
