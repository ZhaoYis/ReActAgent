using System.Globalization;
using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;

namespace ReActAgent.Cli;

/// <summary>
/// 把 Agent 轨迹渲染到控制台的输出目标。
/// </summary>
/// <remarks>
/// <para><b>所在层：</b>控制台输出属于宿主职责，因此该实现放在 Cli 项目而非 Core：
/// 库层不直接写控制台，宿主层才可以决定呈现方式。</para>
/// <para><b>流式体验：</b>模型产出的内容增量会原样输出而不换行，
/// 让用户看到"正在生成"的效果；收到最终答案时不再重复打印同样的文本。</para>
/// <para><b>可观测性：</b>除实时输出外，渲染器还收集轨迹事件，
/// 供任务结束后的时间轴概览使用。</para>
/// <para><b>多代理：</b>主代理与子代理共用同一个渲染器，因此流式缓冲与轮次状态
/// 按执行体分桶：子代理的最终答案不会清掉主代理的流式缓冲，
/// 否则主代理的答案会被重复打印。</para>
/// <para><b>线程安全：</b>本类用互斥锁保护内部状态，允许并发调用。</para>
/// </remarks>
public sealed class ConsoleRenderer : ITraceSink
{
    private const int MaxDisplayChars = 500;

    /// <summary>
    /// 未归属执行体的分桶键：内容增量没有执行体标识，只能归到这里。
    /// </summary>
    private const string UnattributedKey = "";

    private readonly object _gate = new();
    private readonly List<string> _lines = [];
    private readonly List<TraceEvent> _events = [];
    private readonly Dictionary<string, StreamState> _streams = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _lastIterations = new(StringComparer.Ordinal);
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
    /// 因此只能归到未归属的那一份缓冲：子代理的流式文本不应转发到宿主，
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
            GetStream(UnattributedKey).Streamed.Append(delta);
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
            _streams.Clear();
            _lastIterations.Clear();
            _lines.Clear();
            _events.Clear();
            _hasStreamedContent = false;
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
                return _streams.TryGetValue(UnattributedKey, out var state) ? state.Streamed.ToString() : string.Empty;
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
        var state = GetStream(AgentKey(step.AgentName));
        var answer = step.FinalAnswer ?? string.Empty;
        var streamed = state.Streamed.ToString();
        state.Streamed.Clear();
        var wasStreamed = state.HasStreamedContent;
        state.HasStreamedContent = false;

        var prefix = FormatSource(step.AgentName);

        if (wasStreamed && string.Equals(streamed.Trim(), answer.Trim(), StringComparison.Ordinal))
        {
            Console.WriteLine();
            WriteLine(ConsoleColor.Green, $"{prefix}  结论  已给出最终答案");
        }
        else
        {
            WriteLine(ConsoleColor.Green, $"{prefix}  结论  " + answer);
        }

        WriteUsageSummary(step, prefix);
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
    /// 取得指定执行体的流式缓冲，不存在时创建。
    /// </summary>
    /// <param name="key">分桶键。</param>
    /// <returns>流式缓冲。</returns>
    private StreamState GetStream(string key)
    {
        if (!_streams.TryGetValue(key, out var state))
        {
            state = new StreamState();
            _streams[key] = state;
        }

        return state;
    }

    /// <summary>
    /// 格式化来源前缀；未归属时返回空串。
    /// </summary>
    /// <param name="agentName">执行体名称。</param>
    /// <returns>行首前缀。</returns>
    private static string FormatSource(string? agentName) =>
        string.IsNullOrWhiteSpace(agentName) ? string.Empty : $"  [{agentName}]";

    /// <summary>
    /// 把执行体名称映射为状态分桶的键。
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

    /// <summary>
    /// 单个执行体的流式缓冲。
    /// </summary>
    private sealed class StreamState
    {
        /// <summary>
        /// 获取已流式输出的文本。
        /// </summary>
        public StringBuilder Streamed { get; } = new();

        /// <summary>
        /// 获取当前是否已输出过流式内容。
        /// </summary>
        public bool HasStreamedContent { get; set; }
    }
}
