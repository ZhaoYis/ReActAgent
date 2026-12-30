using System.Text.Json;
using ReActAgent.Abstractions.Models;
using ReActAgent.HttpApi.Contracts;
using ReActAgent.HttpApi.Serialization;

namespace ReActAgent.HttpApi.Sse;

/// <summary>
/// 把轨迹事件与内容增量格式化为 SSE 帧。
/// </summary>
public static class SseEventFormatter
{
    /// <summary>
    /// 内容增量事件名。
    /// </summary>
    public const string DeltaEvent = "delta";

    /// <summary>
    /// 轨迹事件名。
    /// </summary>
    public const string EventEvent = "event";

    /// <summary>
    /// 结束事件名。
    /// </summary>
    public const string DoneEvent = "done";

    /// <summary>
    /// 序列化选项：与同步响应共用同一份约定。
    /// </summary>
    /// <remarks>
    /// 非 ASCII 字符不转义，中文内容在 SSE 里保持可读。
    /// 代价是按字节计的长度会变大，对 SSE 无影响。
    /// </remarks>
    private static readonly JsonSerializerOptions SerializerOptions = ReActApiJson.CreateOptions();

    /// <summary>
    /// 把一条 SSE 事件渲染成线上的帧文本。
    /// </summary>
    /// <param name="type">事件名。</param>
    /// <param name="data">事件数据（JSON 文本）。</param>
    /// <returns>帧文本，末尾含空行。</returns>
    public static string Format(string type, string data)
    {
        return $"event: {type}\ndata: {data}\n\n";
    }

    /// <summary>
    /// 生成内容增量事件。
    /// </summary>
    /// <param name="delta">增量文本。</param>
    /// <returns>SSE 事件。</returns>
    public static SseEvent Delta(string delta)
    {
        return new SseEvent(DeltaEvent, JsonSerializer.Serialize(new DeltaPayload(delta), SerializerOptions));
    }

    /// <summary>
    /// 生成轨迹事件。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    /// <returns>SSE 事件。</returns>
    public static SseEvent Event(TraceEvent traceEvent)
    {
        return new SseEvent(EventEvent, JsonSerializer.Serialize(traceEvent, SerializerOptions));
    }

    /// <summary>
    /// 生成结束事件。
    /// </summary>
    /// <param name="result">本次执行的结果。</param>
    /// <returns>SSE 事件。</returns>
    public static SseEvent Done(AgentResult result)
    {
        return new SseEvent(DoneEvent, JsonSerializer.Serialize(ToResponse(result), SerializerOptions));
    }

    /// <summary>
    /// 把执行结果转换成对外的响应对象。
    /// </summary>
    /// <param name="result">执行结果。</param>
    /// <returns>响应对象。</returns>
    public static ChatResponseDto ToResponse(AgentResult result)
    {
        return new ChatResponseDto
        {
            Content = result.Content,
            SessionId = result.SessionId,
            Iterations = result.Iterations,
            Usage = result.Usage,
            EstimatedCost = result.EstimatedCost,
            State = result.State == AgentRunState.Suspended ? "suspended" : "completed",
            PendingQuestion = result.PendingQuestion,
            PendingInteraction = result.PendingInteraction
        };
    }

    /// <summary>
    /// 内容增量的载荷。
    /// </summary>
    /// <param name="Text">增量文本。</param>
    private sealed record DeltaPayload(string Text);
}
