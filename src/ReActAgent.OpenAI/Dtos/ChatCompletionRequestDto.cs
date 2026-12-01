using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReActAgent.OpenAI.Dtos;

/// <summary>
/// 对应 OpenAI 协议请求体 <c>chat/completions</c>。
/// </summary>
internal sealed class ChatCompletionRequestDto
{
    /// <summary>对应 <c>model</c>。</summary>
    [JsonPropertyName("model")]
    public string Model { get; set; } = string.Empty;

    /// <summary>对应 <c>messages</c>。</summary>
    [JsonPropertyName("messages")]
    public List<MessageDto> Messages { get; set; } = [];

    /// <summary>对应 <c>tools</c>；为空时整个字段被省略，避免服务端因空数组报错。</summary>
    [JsonPropertyName("tools")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ToolDto>? Tools { get; set; }

    /// <summary>对应 <c>tool_choice</c>。</summary>
    [JsonPropertyName("tool_choice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? ToolChoice { get; set; }

    /// <summary>对应 <c>temperature</c>。</summary>
    [JsonPropertyName("temperature")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Temperature { get; set; }

    /// <summary>对应 <c>max_tokens</c>。</summary>
    [JsonPropertyName("max_tokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxTokens { get; set; }

    /// <summary>对应 <c>top_p</c>。</summary>
    [JsonPropertyName("top_p")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? TopP { get; set; }

    /// <summary>对应 <c>stop</c>。</summary>
    [JsonPropertyName("stop")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Stop { get; set; }

    /// <summary>对应 <c>stream</c>。</summary>
    [JsonPropertyName("stream")]
    public bool Stream { get; set; }

    /// <summary>对应 <c>stream_options</c>，仅在流式请求中发送。</summary>
    [JsonPropertyName("stream_options")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StreamOptionsDto? StreamOptions { get; set; }

    /// <summary>对应 <c>response_format</c>；未指定结构化输出时整个字段被省略。</summary>
    [JsonPropertyName("response_format")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ResponseFormatDto? ResponseFormat { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议请求体中的消息对象。
/// </summary>
internal sealed class MessageDto
{
    /// <summary>对应 <c>role</c>。</summary>
    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;

    /// <summary>
    /// 对应 <c>content</c>。
    /// </summary>
    /// <remarks>
    /// 助手消息仅携带工具调用时必须为 <c>null</c> 而非空字符串，
    /// 否则部分服务端会拒绝该请求。
    /// </remarks>
    [JsonPropertyName("content")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Content { get; set; }

    /// <summary>对应 <c>tool_calls</c>。</summary>
    [JsonPropertyName("tool_calls")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ToolCallDto>? ToolCalls { get; set; }

    /// <summary>对应 <c>tool_call_id</c>。</summary>
    [JsonPropertyName("tool_call_id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolCallId { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议请求体中的工具定义。
/// </summary>
internal sealed class ToolDto
{
    /// <summary>对应 <c>type</c>，当前仅支持 <c>function</c>。</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "function";

    /// <summary>对应 <c>function</c>。</summary>
    [JsonPropertyName("function")]
    public FunctionDefinitionDto Function { get; set; } = new();
}

/// <summary>
/// 对应 OpenAI 协议请求体中的函数定义。
/// </summary>
internal sealed class FunctionDefinitionDto
{
    /// <summary>对应 <c>function.name</c>。</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>对应 <c>function.description</c>。</summary>
    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    /// <summary>对应 <c>function.parameters</c>，即参数的 JSON Schema。</summary>
    [JsonPropertyName("parameters")]
    public JsonElement Parameters { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议请求体中的工具调用请求。
/// </summary>
internal sealed class ToolCallDto
{
    /// <summary>对应 <c>id</c>。</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>对应 <c>type</c>。</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "function";

    /// <summary>对应 <c>function</c>。</summary>
    [JsonPropertyName("function")]
    public FunctionCallDto Function { get; set; } = new();
}

/// <summary>
/// 对应 OpenAI 协议请求体中的函数调用细节。
/// </summary>
internal sealed class FunctionCallDto
{
    /// <summary>对应 <c>function.name</c>。</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>对应 <c>function.arguments</c>，是参数的 JSON 字符串。</summary>
    [JsonPropertyName("arguments")]
    public string Arguments { get; set; } = "{}";
}

/// <summary>
/// 对应 OpenAI 协议的 <c>stream_options</c> 扩展字段。
/// </summary>
internal sealed class StreamOptionsDto
{
    /// <summary>对应 <c>stream_options.include_usage</c>。</summary>
    [JsonPropertyName("include_usage")]
    public bool IncludeUsage { get; set; }
}
