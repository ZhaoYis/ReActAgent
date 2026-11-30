using System.Text.Json.Serialization;

namespace ReActAgent.OpenAI.Dtos;

/// <summary>
/// 对应 OpenAI 协议流式响应中的增量内容。
/// </summary>
internal sealed class DeltaDto
{
    /// <summary>对应 <c>delta.role</c>，仅首个分片携带。</summary>
    [JsonPropertyName("role")]
    public string? Role { get; set; }

    /// <summary>对应 <c>delta.content</c>，文本增量。</summary>
    [JsonPropertyName("content")]
    public string? Content { get; set; }

    /// <summary>对应 <c>delta.tool_calls</c>，工具调用的增量分片。</summary>
    [JsonPropertyName("tool_calls")]
    public List<ToolCallDeltaDto>? ToolCalls { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议流式响应中的工具调用增量分片。
/// </summary>
internal sealed class ToolCallDeltaDto
{
    /// <summary>
    /// 对应 <c>tool_calls[].index</c>。
    /// </summary>
    /// <remarks>
    /// 该字段标识分片归属的同一次工具调用，是聚合分片的唯一依据。
    /// </remarks>
    [JsonPropertyName("index")]
    public int Index { get; set; }

    /// <summary>对应 <c>tool_calls[].id</c>，通常仅首个分片携带。</summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>对应 <c>tool_calls[].type</c>。</summary>
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    /// <summary>对应 <c>tool_calls[].function</c>。</summary>
    [JsonPropertyName("function")]
    public FunctionCallDeltaDto? Function { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议流式响应中的函数调用增量细节。
/// </summary>
internal sealed class FunctionCallDeltaDto
{
    /// <summary>对应 <c>function.name</c>，通常仅首个分片携带。</summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>
    /// 对应 <c>function.arguments</c>。
    /// </summary>
    /// <remarks>
    /// 该值是增量片段而非完整参数，必须按出现顺序拼接才能还原完整的参数 JSON。
    /// </remarks>
    [JsonPropertyName("arguments")]
    public string? Arguments { get; set; }
}
