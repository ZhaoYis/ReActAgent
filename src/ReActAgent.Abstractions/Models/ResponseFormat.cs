using System.Text.Json;

namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述对模型回复格式的结构化约束。
/// </summary>
public sealed record ResponseFormat
{
    /// <summary>
    /// 要求模型返回 JSON 对象的格式标识。
    /// </summary>
    public const string JsonObjectType = "json_object";

    /// <summary>
    /// 要求模型按给定 JSON Schema 返回的格式标识。
    /// </summary>
    public const string JsonSchemaType = "json_schema";

    /// <summary>
    /// 获取格式类型，取值为 <see cref="JsonObjectType"/> 或 <see cref="JsonSchemaType"/>。
    /// </summary>
    public required string Type { get; init; }

    /// <summary>
    /// 获取 JSON Schema 定义；仅在 <see cref="Type"/> 为 <see cref="JsonSchemaType"/> 时有意义。
    /// </summary>
    /// <remarks>
    /// 保存调用方给出的原始 schema，逐字透传，不做对象化解析。
    /// </remarks>
    public JsonElement? JsonSchema { get; init; }

    /// <summary>
    /// 创建"只要求是 JSON 对象"的格式约束。
    /// </summary>
    /// <returns>格式约束。</returns>
    public static ResponseFormat JsonObject()
    {
        return new ResponseFormat { Type = JsonObjectType };
    }

    /// <summary>
    /// 创建"按给定 JSON Schema 返回"的格式约束。
    /// </summary>
    /// <param name="schema">JSON Schema 定义。</param>
    /// <returns>格式约束。</returns>
    public static ResponseFormat WithJsonSchema(JsonElement schema)
    {
        return new ResponseFormat { Type = JsonSchemaType, JsonSchema = schema };
    }
}
