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
    private readonly ILogger<ToolExecutor> _logger;

    /// <summary>
    /// 使用给定的注册表与执行参数初始化执行器。
    /// </summary>
    /// <param name="registry">工具注册表。</param>
    /// <param name="options">执行参数。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public ToolExecutor(IToolRegistry registry, ToolExecutionOptions options, ILogger<ToolExecutor>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(options);

        _registry = registry;
        _options = options;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ToolExecutor>.Instance;
    }

    /// <summary>
    /// 执行一批工具调用。
    /// </summary>
    /// <param name="calls">待执行的调用请求。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的执行。</param>
    /// <returns>与输入一一对应的执行结果；顺序与输入一致。</returns>
    /// <exception cref="OperationCanceledException">调用方取消时抛出。</exception>
    public async Task<IReadOnlyList<ToolResult>> ExecuteAsync(
        IReadOnlyList<ToolCall> calls,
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
            var tasks = calls.Select(call => ExecuteOneAsync(call, ct)).ToArray();
            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            return results;
        }

        var sequential = new List<ToolResult>(calls.Count);
        foreach (var call in calls)
        {
            sequential.Add(await ExecuteOneAsync(call, ct).ConfigureAwait(false));
        }

        return sequential;
    }

    private async Task<ToolResult> ExecuteOneAsync(ToolCall call, CancellationToken ct)
    {
        ITool tool;
        try
        {
            tool = _registry.Resolve(call.FunctionName);
        }
        catch (ToolNotFoundException ex)
        {
            _logger.LogWarning("工具 {ToolName} 不存在，转为错误观测回喂模型。", call.FunctionName);
            return ToolResult.Failure(call.Id, $"错误: {ex.Message}");
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(_options.Timeout);

        try
        {
            var result = await tool.ExecuteAsync(call, timeoutSource.Token).ConfigureAwait(false);

            return (result with { ToolCallId = call.Id }) with
            {
                Content = Truncate(result.Content),
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 调用方主动取消属于正常的中止语义，不降级为错误观测。
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("工具 {ToolName} 执行超时。", call.FunctionName);
            return ToolResult.Failure(
                call.Id,
                $"错误: 工具 {call.FunctionName} 执行超时（{_options.Timeout.TotalSeconds:0.##} 秒）。");
        }
        catch (ToolExecutionException ex)
        {
            _logger.LogWarning(ex, "工具 {ToolName} 执行失败。", call.FunctionName);
            return ToolResult.Failure(call.Id, $"错误: 工具 {call.FunctionName} 执行失败：{ex.Message}");
        }
        catch (Exception ex)
        {
            // 这里刻意兜住所有异常：工具内部的不预期错误同样不应终止整个 Agent 流程。
            _logger.LogError(ex, "工具 {ToolName} 执行出现未预期错误。", call.FunctionName);
            return ToolResult.Failure(call.Id, $"错误: 工具 {call.FunctionName} 执行失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 截断过长的工具输出。
    /// </summary>
    /// <param name="content">原始输出。</param>
    /// <returns>截断后的输出。</returns>
    /// <remarks>
    /// 截断是必要的：工具可能返回整份文件或超长网页，
    /// 直接回填会迅速耗尽上下文窗口，也会把敏感内容写进轨迹。
    /// </remarks>
    private string Truncate(string content)
    {
        if (content.Length <= _options.MaxOutputChars)
        {
            return content;
        }

        var suffix = $"\n...[输出已截断，原始长度 {content.Length} 字符]";
        var keep = Math.Max(0, _options.MaxOutputChars - suffix.Length);
        return string.Concat(content.AsSpan(0, keep), suffix);
    }
}
