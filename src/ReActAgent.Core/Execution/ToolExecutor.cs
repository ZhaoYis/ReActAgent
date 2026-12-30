using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 负责解析并执行工具调用，把结果与失败统一转换为可回喂模型的观测。
/// </summary>
public sealed class ToolExecutor : IToolExecutor
{
    private readonly IToolRegistry _registry;
    private readonly ToolExecutionOptions _options;
    private readonly IToolCallGuard _guard;
    private readonly IAgentHooks _hooks;
    private readonly ILogger<ToolExecutor> _logger;

    /// <summary>
    /// 使用给定的注册表、执行参数与判定器初始化执行器。
    /// </summary>
    /// <param name="registry">工具注册表。</param>
    /// <param name="options">执行参数。</param>
    /// <param name="guard">调用判定器；负责钩子否决、人工确认与授权查询。</param>
    /// <param name="hooks">生命周期钩子；工具成功执行后通知宿主。为 <see langword="null"/> 时使用空实现。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/>、<paramref name="options"/>
    /// 或 <paramref name="guard"/> 为 <see langword="null"/> 时抛出。</exception>
    public ToolExecutor(
        IToolRegistry registry,
        IOptions<ToolExecutionOptions> options,
        IToolCallGuard guard,
        IAgentHooks? hooks = null,
        ILogger<ToolExecutor>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(guard);

        _registry = registry;
        _options = options.Value;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ToolExecutor>.Instance;
        _guard = guard;
        _hooks = hooks ?? NoOpAgentHooks.Instance;
    }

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
        string? sessionId = null,
        CancellationToken ct = default)
    {
        return await ExecuteCallsAsync(calls, sessionId, null, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 执行一次已获用户明确批准的工具调用。
    /// </summary>
    /// <param name="call">已获批准的工具调用。</param>
    /// <param name="sessionId">会话标识；授权记录以会话为界。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>该次调用的执行结果。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="ArgumentException"><paramref name="sessionId"/> 为空时抛出。</exception>
    public async Task<ToolResult> ExecuteApprovedAsync(ToolCall call, string sessionId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        var results = await ExecuteCallsAsync([call], sessionId, call.Id, ct).ConfigureAwait(false);
        return results[0];
    }

    private async Task<IReadOnlyList<ToolResult>> ExecuteCallsAsync(
        IReadOnlyList<ToolCall> calls,
        string? sessionId,
        string? approvedCallId,
        CancellationToken ct)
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
            var tasks = calls.Select(call => ExecuteOneAsync(
                call,
                sessionId,
                string.Equals(call.Id, approvedCallId, StringComparison.Ordinal),
                ct)).ToArray();
            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            return results;
        }

        var sequential = new List<ToolResult>(calls.Count);
        foreach (var call in calls)
        {
            sequential.Add(await ExecuteOneAsync(
                call,
                sessionId,
                string.Equals(call.Id, approvedCallId, StringComparison.Ordinal),
                ct).ConfigureAwait(false));
        }

        return sequential;
    }

    private async Task<ToolResult> ExecuteOneAsync(
        ToolCall call,
        string? sessionId,
        bool approvalGranted,
        CancellationToken ct)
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

        var decision = await _guard.EvaluateAsync(tool, call, sessionId, approvalGranted, ct).ConfigureAwait(false);

        if (!decision.IsAllowed)
        {
            _logger.LogWarning(
                "工具 {ToolName} 的调用被拒绝：{Reason}",
                call.FunctionName,
                decision.Reason);

            return Failure(
                call.Id,
                decision.ErrorName!,
                $"错误: 工具 {call.FunctionName} 的调用未获允许（{decision.Reason}），未执行。",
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
                OutputLength = originalLength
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
        catch (UserInputRequiredException ex)
        {
            // 需要人工输入不是失败：结果带上稳定身份，Agent 据此进入挂起状态。
            _logger.LogInformation("工具 {ToolName} 需要人工输入：{Question}", call.FunctionName, ex.Question);

            return new ToolResult
            {
                ToolCallId = call.Id,
                Content = ex.Question,
                IsError = false,
                ErrorName = ToolErrorNames.UserInputRequired,
                PendingOptions = ex.Options,
                Duration = stopwatch.Elapsed
            };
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
    /// 通知宿主钩子工具调用已完成。
    /// </summary>
    /// <param name="call">已执行的调用。</param>
    /// <param name="result">工具执行结果（已按上限截断）。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    /// <remarks>
    /// 钩子异常不改变已经得到的工具结果：调用方取消时向上抛出，其它异常只记警告。
    /// </remarks>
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
    /// 构造一条失败的工具结果，并附上执行耗时与错误身份。
    /// </summary>
    private static ToolResult Failure(string toolCallId, string errorName, string content, TimeSpan duration)
    {
        return ToolResult.Failure(toolCallId, content) with
        {
            ErrorName = errorName,
            Duration = duration
        };
    }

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
