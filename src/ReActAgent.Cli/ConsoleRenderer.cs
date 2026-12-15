using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;

namespace ReActAgent.Cli;

/// <summary>
/// 把 Agent 轨迹渲染到控制台的输出目标。
/// </summary>
public sealed class ConsoleRenderer : ITraceSinkContributor
{
    private const int MaxDisplayChars = 500;

    private readonly object _gate = new();
    private readonly List<string> _lines = [];
    private readonly List<TraceEvent> _events = [];
    private readonly Dictionary<string, int> _lastIterations = new(StringComparer.Ordinal);
    private readonly TracingOptions _tracing;

    /// <summary>
    /// 使用轨迹配置初始化渲染器。
    /// </summary>
    /// <param name="options">
    /// 轨迹配置；其中的 <see cref="TracingOptions.Console"/> 决定是否输出到控制台。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public ConsoleRenderer(IOptions<TracingOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _tracing = options.Value;
    }

    /// <summary>
    /// 获取该来源当前是否启用。
    /// </summary>
    /// <remarks>
    /// 由轨迹配置决定：关闭后不往控制台写轨迹，
    /// 组合输出目标据此把它排除在外。
    /// </remarks>
    public bool IsEnabled => _tracing.Console;

    /// <summary>
    /// 活动流：最近一次模型调用已输出的增量文本。
    /// </summary>
    /// <remarks>
    /// 只有一条：增量没有执行体标识，按执行体分桶在数据上不可行。
    /// </remarks>
    private readonly StringBuilder _streamed = new();

    /// <summary>
    /// 是否已输出过流式内容。
    /// </summary>
    private bool _hasStreamedContent;

    /// <summary>
    /// 记录一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    public void OnStep(AgentStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        lock (_gate)
        {
            EnsureRoundSeparator(step.AgentName, step.Iteration);

            var prefix = FormatSource(step.AgentName);

            switch (step.Phase)
            {
                case AgentStepPhase.Reasoning:
                    EnsureLineStart();
                    WriteLine(ConsoleColor.DarkGray, $"{prefix}  思考  {step.Thought}{FormatTiming(step)}");
                    break;

                case AgentStepPhase.Action:
                    // 行动步骤意味着这次模型调用产出的是工具调用而不是答案：
                    // 它的流式文本是中间产物。留着会与下一次调用的文本混在一起，
                    // 让最终答案的比对失真。
                    ClearStream();
                    EnsureLineStart();
                    WriteLine(ConsoleColor.Cyan, $"{prefix}  行动  {step.ToolName}({Truncate(step.ArgumentsJson, 200)})");
                    break;

                case AgentStepPhase.Observation:
                    EnsureLineStart();
                    var color = step.IsError ? ConsoleColor.Red : ConsoleColor.DarkGreen;
                    var label = step.IsError ? "错误" : "观测";
                    var failure = step.IsError && step.ErrorName is not null ? $"（{step.ErrorName}）" : string.Empty;
                    WriteLine(
                        color,
                        $"{prefix}  {label}  {step.ToolName} → {Truncate(step.Observation, MaxDisplayChars)}{failure}{FormatTiming(step)}");
                    break;

                case AgentStepPhase.FinalAnswer:
                    EnsureLineStart();
                    WriteFinalAnswer(step);
                    break;

                default:
                    break;
            }
        }
    }

    /// <summary>
    /// 记录一段流式输出的内容增量。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    /// <remarks>
    /// 内容增量没有执行体标识（见 <see cref="ITraceSink.OnContentDelta"/>），
    /// 因此只能落进唯一的一条活动流：子代理的流式文本不应转发到宿主，
    /// 否则会与主代理的输出交错。
    /// </remarks>
    public void OnContentDelta(string delta)
    {
        if (string.IsNullOrEmpty(delta))
        {
            return;
        }

        lock (_gate)
        {
            _hasStreamedContent = true;
            _streamed.Append(delta);
            Console.Write(delta);
        }
    }

    /// <summary>
    /// 记录一条轨迹事件。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    /// <remarks>
    /// 重试事件会实时提示：重试是用户感知不到但影响很大的事实，
    /// 静默重试会让“模型慢”与“模型被限流”看起来一模一样。
    /// </remarks>
    public void OnEvent(TraceEvent traceEvent)
    {
        ArgumentNullException.ThrowIfNull(traceEvent);

        lock (_gate)
        {
            _events.Add(traceEvent);

            if (traceEvent.Type != TraceEventType.ModelRetry)
            {
                return;
            }

            EnsureLineStart();
            WriteLine(
                ConsoleColor.Yellow,
                $"{FormatSource(traceEvent.AgentName)}  重试  模型调用失败（{traceEvent.ErrorName}），第 {traceEvent.Attempt} 次尝试后重试。");
        }
    }

    /// <summary>
    /// 清空上一次任务残留的渲染状态。
    /// </summary>
    /// <remarks>
    /// <para>渲染器在宿主进程内是单例，会被多次任务复用。
    /// 若上一次任务以异常结束（超时、迭代超限），它的流式内容仍留在缓冲区里，
    /// 会导致下一次任务拿旧内容与新答案做比较，判定失真；缓冲区也会持续增长。</para>
    /// <para>因此每次任务开始前必须调用本方法重置状态。</para>
    /// </remarks>
    public void Reset()
    {
        lock (_gate)
        {
            _lastIterations.Clear();
            _lines.Clear();
            _events.Clear();
            ClearStream();
        }
    }

    /// <summary>
    /// 获取当前缓冲的流式内容，供单元测试观察状态。
    /// </summary>
    internal string StreamedContent
    {
        get
        {
            lock (_gate)
            {
                return _streamed.ToString();
            }
        }
    }

    /// <summary>
    /// 获取当前是否已输出过流式内容，供单元测试观察状态。
    /// </summary>
    internal bool HasStreamedContent
    {
        get
        {
            lock (_gate)
            {
                return _hasStreamedContent;
            }
        }
    }

    /// <summary>
    /// 获取已渲染的行，供单元测试断言输出内容。
    /// </summary>
    internal IReadOnlyList<string> Lines
    {
        get
        {
            lock (_gate)
            {
                return _lines.ToArray();
            }
        }
    }

    /// <summary>
    /// 获取已收集的轨迹事件，供时间轴概览使用。
    /// </summary>
    public IReadOnlyList<TraceEvent> Events
    {
        get
        {
            lock (_gate)
            {
                return _events.ToArray();
            }
        }
    }

    /// <summary>
    /// 输出最终答案与本次任务的用量汇总。
    /// </summary>
    /// <param name="step">收尾阶段步骤。</param>
    /// <remarks>
    /// 若答案已经通过流式增量输出过，则只补一个换行与提示，避免同一段文本出现两次。
    /// </remarks>
    private void WriteFinalAnswer(AgentStep step)
    {
        var answer = step.FinalAnswer ?? string.Empty;
        var streamed = _streamed.ToString();

        var prefix = FormatSource(step.AgentName);

        if (_hasStreamedContent && string.Equals(streamed.Trim(), answer.Trim(), StringComparison.Ordinal))
        {
            // 答案已经通过流式增量输出过：只补一个换行与提示，避免同一段文本出现两次。
            // 命中即消费活动流：这段文本属于本执行体。
            ClearStream();
            Console.WriteLine();
            WriteLine(ConsoleColor.Green, $"{prefix}  结论  已给出最终答案");
        }
        else
        {
            // 答案没有被流式输出过：完整打印。
            // 不消费活动流——那是流主人的缓冲，别人的收尾步骤无权清空它。
            WriteLine(ConsoleColor.Green, $"{prefix}  结论  " + answer);
        }

        WriteUsageSummary(step, prefix);
    }

    /// <summary>
    /// 清空活动流。
    /// </summary>
    private void ClearStream()
    {
        _streamed.Clear();
        _hasStreamedContent = false;
    }

    /// <summary>
    /// 输出本次任务的 token 用量汇总。
    /// </summary>
    private void WriteUsageSummary(AgentStep step, string prefix)
    {
        var usage = step.Usage;
        if (usage is null)
        {
            return;
        }

        var reason = step.TerminationReason is null ? string.Empty : $" · 终止原因 {step.TerminationReason}";
        WriteLine(
            ConsoleColor.DarkGray,
            $"{prefix}  汇总  token {usage.TotalTokens}（输入 {usage.PromptTokens} / 输出 {usage.CompletionTokens}"
            + $" / 缓存读 {usage.CacheReadTokens} / 推理 {usage.ReasoningTokens}）{reason}");
    }

    /// <summary>
    /// 在迭代序号变化时打印轮次分隔行。
    /// </summary>
    private void EnsureRoundSeparator(string? agentName, int iteration)
    {
        var key = AgentKey(agentName);

        if (_lastIterations.TryGetValue(key, out var last) && last == iteration)
        {
            return;
        }

        _lastIterations[key] = iteration;

        EnsureLineStart();

        var suffix = string.IsNullOrWhiteSpace(agentName) ? string.Empty : $" · {agentName}";
        WriteLine(ConsoleColor.DarkGray, $"── 第 {iteration + 1} 轮{suffix} ──");
    }

    /// <summary>
    /// 格式化来源前缀；未归属时返回空串。
    /// </summary>
    /// <param name="agentName">执行体名称。</param>
    /// <returns>行首前缀。</returns>
    private static string FormatSource(string? agentName) =>
        string.IsNullOrWhiteSpace(agentName) ? string.Empty : $"  [{agentName}]";

    /// <summary>
    /// 把执行体名称映射为轮次计数的分桶键。
    /// </summary>
    /// <param name="agentName">执行体名称。</param>
    /// <returns>分桶键。</returns>
    private static string AgentKey(string? agentName) => agentName ?? string.Empty;

    /// <summary>
    /// 格式化耗时与首字延迟后缀。
    /// </summary>
    private static string FormatTiming(AgentStep step)
    {
        var parts = new List<string>(2);

        if (step.Duration is not null)
        {
            parts.Add($"耗时 {FormatDuration(step.Duration.Value)}");
        }

        if (step.TimeToFirstToken is not null)
        {
            parts.Add($"首字 {FormatDuration(step.TimeToFirstToken.Value)}");
        }

        return parts.Count == 0 ? string.Empty : $"  [{string.Join(" · ", parts)}]";
    }

    /// <summary>
    /// 把时长格式化为易读文本。
    /// </summary>
    /// <remarks>
    /// 毫秒级用毫秒表示，超过一秒改用秒：
    /// 轨迹里最常出现的是几十毫秒的工具耗时。
    /// </remarks>
    internal static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalSeconds >= 1)
        {
            return duration.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s";
        }

        return duration.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture) + "ms";
    }

    private static void EnsureLineStart()
    {
        if (Console.CursorLeft > 0)
        {
            Console.WriteLine();
        }
    }

    private void WriteLine(ConsoleColor color, string text)
    {
        _lines.Add(text);

        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ForegroundColor = previous;
    }

    private static string Truncate(string? text, int maxChars)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var normalized = text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ');
        return normalized.Length <= maxChars
            ? normalized
            : string.Concat(normalized.AsSpan(0, maxChars), "…");
    }
}
