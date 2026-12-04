using System.Text.Json;
using System.Text.Json.Serialization;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Hosting;

/// <summary>
/// 把轨迹事件与内容增量格式化为 SSE 帧。
/// </summary>
/// <remarks>
/// <para><b>为什么单独成类：</b>格式化是纯函数，与 HTTP 无关，
/// 因此可以脱离网络单独验证帧的结构。</para>
/// <para><b>帧结构：</b>标准 <c>event:</c> / <c>data:</c> 两行加一个空行结尾；
/// 数据一律是 JSON 文本，换行由 JSON 转义，不会破坏帧结构。</para>
/// <para><b>线程安全：</b>本类型不可变，静态方法无状态。</para>
/// </remarks>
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
    /// 序列化选项：camelCase 且不转义非 ASCII。
    /// </summary>
    /// <remarks>
    /// 不转义非 ASCII 是为了中文内容在 SSE 里保持可读；
    /// 代价是按字节计的长度会变大，对 SSE 无影响。
    /// </remarks>
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,

        // 枚举按名称输出：消费方读的是"toolCall"而不是 5。
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// 把一条 SSE 事件渲染成线上的帧文本。
    /// </summary>
    /// <param name="type">事件名。</param>
    /// <param name="data">事件数据（JSON 文本）。</param>
    /// <returns>帧文本，末尾含空行。</returns>
    public static string Format(string type, string data) =>
        $"event: {type}\ndata: {data}\n\n";

    /// <summary>
    /// 生成内容增量事件。
    /// </summary>
    /// <param name="delta">增量文本。</param>
    /// <returns>SSE 事件。</returns>
    public static SseEvent Delta(string delta) =>
        new(DeltaEvent, JsonSerializer.Serialize(new DeltaPayload(delta), SerializerOptions));

    /// <summary>
    /// 生成轨迹事件。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    /// <returns>SSE 事件。</returns>
    public static SseEvent Event(TraceEvent traceEvent) =>
        new(EventEvent, JsonSerializer.Serialize(traceEvent, SerializerOptions));

    /// <summary>
    /// 生成结束事件。
    /// </summary>
    /// <param name="result">本次执行的结果。</param>
    /// <returns>SSE 事件。</returns>
    public static SseEvent Done(AgentResult result) =>
        new(DoneEvent, JsonSerializer.Serialize(ToResponse(result), SerializerOptions));

    /// <summary>
    /// 把执行结果转换成对外的响应对象。
    /// </summary>
    /// <param name="result">执行结果。</param>
    /// <returns>响应对象。</returns>
    public static ChatResponseDto ToResponse(AgentResult result) => new()
    {
        Content = result.Content,
        SessionId = result.SessionId,
        Iterations = result.Iterations,
        Usage = result.Usage,
        EstimatedCost = result.EstimatedCost,
        State = result.State == AgentRunState.Suspended ? "suspended" : "completed",
        PendingQuestion = result.PendingQuestion,
    };

    /// <summary>
    /// 内容增量的载荷。
    /// </summary>
    /// <param name="Text">增量文本。</param>
    private sealed record DeltaPayload(string Text);
}
