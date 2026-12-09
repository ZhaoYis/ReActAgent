using System.Security.Cryptography;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.OpenTelemetry;

/// <summary>
/// 把轨迹事件映射为 OTLP 跨度。
/// </summary>
/// <remarks>
/// <para><b>轨迹划分：</b>以 <see cref="TraceEventType.TurnStart"/> 为界划分轨迹：
/// 每轮开始生成新的 traceId 与"轮次"父跨度，本轮内的其它事件都是它的子跨度。</para>
/// <para><b>线程安全：</b>本类持有当前轮次的标识，**非线程安全**；
/// 每个输出目标应独占一个实例，并发执行时建议按执行隔离输出目标。</para>
/// <para><b>副作用：</b>无；只做映射，不做 I/O。</para>
/// </remarks>
public sealed class OtlpEventMapper
{
    private readonly Func<int, string> _idFactory;

    private string _traceId = NewHex(16);
    private string? _turnSpanId;

    /// <summary>
    /// 使用默认的随机标识生成器初始化映射器。
    /// </summary>
    public OtlpEventMapper()
        : this(NewHex)
    {
    }

    /// <summary>
    /// 使用给定的标识生成器初始化映射器。
    /// </summary>
    /// <param name="idFactory">
    /// 生成指定字节数十六进制标识的委托（轨迹标识 16 字节、跨度标识 8 字节）；
    /// 测试用它产出可预测的标识。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="idFactory"/> 为 <see langword="null"/> 时抛出。</exception>
    public OtlpEventMapper(Func<int, string> idFactory)
    {
        ArgumentNullException.ThrowIfNull(idFactory);

        _idFactory = idFactory;
    }

    /// <summary>
    /// 获取当前轨迹标识。
    /// </summary>
    public string TraceId => _traceId;

    /// <summary>
    /// 把一条轨迹事件映射为跨度。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    /// <returns>映射出的跨度。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="traceEvent"/> 为 <see langword="null"/> 时抛出。</exception>
    public OtlpSpan Map(TraceEvent traceEvent)
    {
        ArgumentNullException.ThrowIfNull(traceEvent);

        var spanId = _idFactory(8);
        var isTurnStart = traceEvent.Type == TraceEventType.TurnStart;

        if (isTurnStart)
        {
            // 新的一轮：换一条轨迹，并把本轮事件挂到这个跨度下。
            _traceId = NewHex(16);
            _turnSpanId = spanId;
        }

        var end = traceEvent.DurationMs is { } duration
            ? traceEvent.Timestamp.AddMilliseconds(duration)
            : (DateTimeOffset?)null;

        return new OtlpSpan
        {
            TraceId = _traceId,
            SpanId = spanId,
            ParentSpanId = isTurnStart ? null : _turnSpanId,
            Name = MapName(traceEvent.Type),
            StartTimeUnixNano = OtlpTimestamp.ToUnixNano(traceEvent.Timestamp),
            EndTimeUnixNano = end is { } value ? OtlpTimestamp.ToUnixNano(value) : null,
            Attributes = MapAttributes(traceEvent),
            Status = traceEvent.IsError
                ? new OtlpStatus { Code = 2, Message = traceEvent.ErrorName }
                : new OtlpStatus { Code = 1 },
        };
    }

    /// <summary>
    /// 把事件类型映射为跨度名称。
    /// </summary>
    /// <param name="type">事件类型。</param>
    /// <returns>跨度名称。</returns>
    private static string MapName(TraceEventType type) => type switch
    {
        TraceEventType.TurnStart => "agent.turn.start",
        TraceEventType.TurnEnd => "agent.turn.end",
        TraceEventType.ModelCall => "model.call",
        TraceEventType.ModelRetry => "model.retry",
        TraceEventType.ToolCall => "tool.call",
        TraceEventType.ToolResult => "tool.result",
        _ => type.ToString().ToLowerInvariant(),
    };

    /// <summary>
    /// 把事件字段映射为跨度属性。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    /// <returns>属性集合。</returns>
    private static IReadOnlyList<OtlpAttribute> MapAttributes(TraceEvent traceEvent)
    {
        var attributes = new List<OtlpAttribute>();

        void AddString(string key, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                attributes.Add(new OtlpAttribute(key, new OtlpAttributeValue { StringValue = value }));
            }
        }

        void AddInt(string key, int? value)
        {
            if (value is { } number)
            {
                attributes.Add(new OtlpAttribute(key, new OtlpAttributeValue { IntValue = number }));
            }
        }

        AddInt("iteration", traceEvent.Iteration);
        AddString("agent_name", traceEvent.AgentName);
        AddString("name", traceEvent.Name);
        AddString("tool_call_id", traceEvent.ToolCallId);
        AddInt("duration_ms", traceEvent.DurationMs is { } duration ? (int)duration : null);
        AddString("error_name", traceEvent.ErrorName);
        AddString("termination_reason", traceEvent.TerminationReason);

        if (traceEvent.Usage is { } usage)
        {
            AddInt("prompt_tokens", usage.PromptTokens);
            AddInt("completion_tokens", usage.CompletionTokens);
            AddInt("total_tokens", usage.TotalTokens);
        }

        if (traceEvent.IsError)
        {
            attributes.Add(new OtlpAttribute(
                "is_error",
                new OtlpAttributeValue { BoolValue = true }));
        }

        return attributes;
    }

    /// <summary>
    /// 生成指定字节数的随机十六进制标识。
    /// </summary>
    /// <param name="byteCount">字节数。</param>
    /// <returns>十六进制字符串。</returns>
    private static string NewHex(int byteCount) =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(byteCount)).ToLowerInvariant();
}
