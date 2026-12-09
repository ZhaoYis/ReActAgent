using ReActAgent.Abstractions.Models;
namespace ReActAgent.Core.Observability;

/// <summary>
/// 把轨迹事件投影成时间线片段。
/// </summary>
/// <remarks>
/// <para><b>职责：</b>投影是纯函数——同样的事件序列总是得到同样的片段序列，
/// 不依赖时间、不修改输入。</para>
/// <para><b>配对：</b>工具调用与工具结果通过 <see cref="TraceEvent.ToolCallId"/> 配对，
/// 不依赖事件顺序，因此并行执行的工具也能正确合成一个片段。</para>
/// <para><b>配对的完整键：</b>配对键是（执行体名称，工具调用标识）而不是单独的调用标识：
/// 主代理与子代理各自可能产生 <c>call_1</c>，只按调用标识配对会跨代理串台。</para>
/// <para><b>缺失语义：</b>没有结果事件的工具调用会保留为"进行中"片段，
/// 结束时刻留空而不是补当前时间——虚构的结束时刻会误导排查。</para>
/// </remarks>
public static class TrajectoryProjection
{
    /// <summary>
    /// 把事件序列投影成时间线片段。
    /// </summary>
    /// <param name="events">轨迹事件序列。</param>
    /// <returns>按开始时刻排列的时间线片段。</returns>
    public static IReadOnlyList<TrajectorySegment> Project(IReadOnlyList<TraceEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);

        var segments = new List<TrajectorySegment>();
        var pendingTools = new Dictionary<(string? AgentName, string ToolCallId), int>();

        foreach (var traceEvent in events)
        {
            switch (traceEvent.Type)
            {
                case TraceEventType.ModelCall:
                    segments.Add(ModelSegment(traceEvent));
                    break;

                case TraceEventType.ToolCall:
                    // 没有调用标识就无法与结果配对，不登记为待配对项：
                    // 结果会作为独立片段保留，不会丢失信息。
                    if (traceEvent.ToolCallId is not null)
                    {
                        pendingTools[(traceEvent.AgentName, traceEvent.ToolCallId)] = segments.Count;
                    }

                    segments.Add(ToolSegment(traceEvent));
                    break;

                case TraceEventType.ToolResult:
                    CompleteTool(segments, pendingTools, traceEvent);
                    break;

                case TraceEventType.ModelRetry:
                    segments.Add(RetrySegment(traceEvent));
                    break;

                case TraceEventType.Error:
                    segments.Add(ErrorSegment(traceEvent));
                    break;

                default:
                    break;
            }
        }

        return segments
            .OrderBy(s => s.StartedAt)
            .ThenBy(s => s.Kind)
            .Select((segment, index) => segment with { Index = index + 1 })
            .ToArray();
    }

    private static TrajectorySegment ModelSegment(TraceEvent traceEvent) => new()
    {
        Kind = TrajectorySegmentKind.Model,
        Index = 0,
        StartedAt = traceEvent.Timestamp,
        CompletedAt = traceEvent.DurationMs is null ? null : traceEvent.Timestamp.AddMilliseconds(traceEvent.DurationMs.Value),
        Duration = traceEvent.DurationMs is null ? null : TimeSpan.FromMilliseconds(traceEvent.DurationMs.Value),
        TimeToFirstToken = traceEvent.TimeToFirstTokenMs is null
            ? null
            : TimeSpan.FromMilliseconds(traceEvent.TimeToFirstTokenMs.Value),
        Label = traceEvent.Name,
        Usage = traceEvent.Usage,
        Iteration = traceEvent.Iteration,
        AgentName = traceEvent.AgentName,
    };

    private static TrajectorySegment ToolSegment(TraceEvent traceEvent) => new()
    {
        Kind = TrajectorySegmentKind.Tool,
        Index = 0,
        StartedAt = traceEvent.Timestamp,
        Label = traceEvent.Name,
        Detail = traceEvent.ArgumentsJson,
        Iteration = traceEvent.Iteration,
        AgentName = traceEvent.AgentName,
    };

    private static TrajectorySegment RetrySegment(TraceEvent traceEvent) => new()
    {
        Kind = TrajectorySegmentKind.Retry,
        Index = 0,
        StartedAt = traceEvent.Timestamp,
        CompletedAt = traceEvent.DurationMs is null ? null : traceEvent.Timestamp.AddMilliseconds(traceEvent.DurationMs.Value),
        Duration = traceEvent.DurationMs is null ? null : TimeSpan.FromMilliseconds(traceEvent.DurationMs.Value),
        Label = traceEvent.ErrorName,
        Detail = traceEvent.ErrorReason,
        IsError = true,
        AgentName = traceEvent.AgentName,
    };

    private static TrajectorySegment ErrorSegment(TraceEvent traceEvent) => new()
    {
        Kind = TrajectorySegmentKind.Error,
        Index = 0,
        StartedAt = traceEvent.Timestamp,
        Label = traceEvent.ErrorName,
        Detail = traceEvent.ErrorReason,
        IsError = true,
        Iteration = traceEvent.Iteration,
        AgentName = traceEvent.AgentName,
    };

    /// <summary>
    /// 用工具结果补全对应的工具调用片段。
    /// </summary>
    private static void CompleteTool(
        List<TrajectorySegment> segments,
        Dictionary<(string? AgentName, string ToolCallId), int> pendingTools,
        TraceEvent traceEvent)
    {
        var toolCallId = traceEvent.ToolCallId;

        if (toolCallId is null || !pendingTools.TryGetValue((traceEvent.AgentName, toolCallId), out var index))
        {
            // 找不到配对的调用：保留为独立的结果片段，避免丢失信息。
            segments.Add(new TrajectorySegment
            {
                Kind = TrajectorySegmentKind.Tool,
                Index = 0,
                StartedAt = traceEvent.Timestamp,
                Label = traceEvent.Name,
                Detail = traceEvent.Observation,
                IsError = traceEvent.IsError,
                Iteration = traceEvent.Iteration,
                AgentName = traceEvent.AgentName,
            });

            return;
        }

        pendingTools.Remove((traceEvent.AgentName, toolCallId));

        var call = segments[index];
        segments[index] = call with
        {
            CompletedAt = traceEvent.Timestamp,
            Duration = traceEvent.DurationMs is null ? null : TimeSpan.FromMilliseconds(traceEvent.DurationMs.Value),
            IsError = traceEvent.IsError,
            Detail = traceEvent.Observation ?? call.Detail,
        };
    }
}
