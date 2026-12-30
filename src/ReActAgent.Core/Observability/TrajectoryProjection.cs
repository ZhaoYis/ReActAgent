using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把轨迹事件投影成时间线片段。
/// </summary>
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

    private static TrajectorySegment ModelSegment(TraceEvent traceEvent)
    {
        return new TrajectorySegment
        {
            Kind = TrajectorySegmentKind.Model,
            Index = 0,
            StartedAt = traceEvent.Timestamp,
            CompletedAt = traceEvent.DurationMs is null
                ? null
                : traceEvent.Timestamp.AddMilliseconds(traceEvent.DurationMs.Value),
            Duration = traceEvent.DurationMs is null ? null : TimeSpan.FromMilliseconds(traceEvent.DurationMs.Value),
            TimeToFirstToken = traceEvent.TimeToFirstTokenMs is null
                ? null
                : TimeSpan.FromMilliseconds(traceEvent.TimeToFirstTokenMs.Value),
            Label = traceEvent.Name,
            Usage = traceEvent.Usage,
            Iteration = traceEvent.Iteration,
            AgentName = traceEvent.AgentName
        };
    }

    private static TrajectorySegment ToolSegment(TraceEvent traceEvent)
    {
        return new TrajectorySegment
        {
            Kind = TrajectorySegmentKind.Tool,
            Index = 0,
            StartedAt = traceEvent.Timestamp,
            Label = traceEvent.Name,
            Detail = traceEvent.ArgumentsJson,
            Iteration = traceEvent.Iteration,
            AgentName = traceEvent.AgentName
        };
    }

    private static TrajectorySegment RetrySegment(TraceEvent traceEvent)
    {
        return new TrajectorySegment
        {
            Kind = TrajectorySegmentKind.Retry,
            Index = 0,
            StartedAt = traceEvent.Timestamp,
            CompletedAt = traceEvent.DurationMs is null
                ? null
                : traceEvent.Timestamp.AddMilliseconds(traceEvent.DurationMs.Value),
            Duration = traceEvent.DurationMs is null ? null : TimeSpan.FromMilliseconds(traceEvent.DurationMs.Value),
            Label = traceEvent.ErrorName,
            Detail = traceEvent.ErrorReason,
            IsError = true,
            AgentName = traceEvent.AgentName
        };
    }

    private static TrajectorySegment ErrorSegment(TraceEvent traceEvent)
    {
        return new TrajectorySegment
        {
            Kind = TrajectorySegmentKind.Error,
            Index = 0,
            StartedAt = traceEvent.Timestamp,
            Label = traceEvent.ErrorName,
            Detail = traceEvent.ErrorReason,
            IsError = true,
            Iteration = traceEvent.Iteration,
            AgentName = traceEvent.AgentName
        };
    }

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
                AgentName = traceEvent.AgentName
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
            Detail = traceEvent.Observation ?? call.Detail
        };
    }
}
