using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReActAgent.OpenAI.Dtos;

/// <summary>
/// 对应 OpenAI 协议请求体中的 <c>response_format</c>。
/// </summary>
internal sealed class ResponseFormatDto
{
    /// <summary>对应 <c>response_format.type</c>。</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    /// <summary>对应 <c>response_format.json_schema</c>；仅在类型为 <c>json_schema</c> 时发送。</summary>
    [JsonPropertyName("json_schema")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonSchemaDto? JsonSchema { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议请求体中的 <c>response_format.json_schema</c>。
/// </summary>
internal sealed class JsonSchemaDto
{
    /// <summary>对应 <c>json_schema.name</c>，用于服务端标识该 schema。</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "response";

    /// <summary>对应 <c>json_schema.schema</c>，即真正的 JSON Schema 定义。</summary>
    [JsonPropertyName("schema")]
    public JsonElement Schema { get; set; }

    /// <summary>对应 <c>json_schema.strict</c>；为 <see langword="null"/> 时不发送该字段。</summary>
    [JsonPropertyName("strict")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Strict { get; set; }
}
