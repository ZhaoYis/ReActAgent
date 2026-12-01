using System.Text.Json;

namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述对模型回复格式的结构化约束。
/// </summary>
/// <remarks>
/// 该类型只是请求侧的声明：它不解析模型输出，
/// 也不保证服务端一定按约束返回（各厂商实现并不一致）。
/// </remarks>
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
    /// 刻意保存原始 <see cref="JsonElement"/> 而不是对象化模型：
    /// schema 结构由调用方给出，逐字透传可避免序列化往返造成的差异。
    /// </remarks>
    public JsonElement? JsonSchema { get; init; }

    /// <summary>
    /// 创建"只要求是 JSON 对象"的格式约束。
    /// </summary>
    /// <returns>格式约束。</returns>
    public static ResponseFormat JsonObject() => new() { Type = JsonObjectType };

    /// <summary>
    /// 创建"按给定 JSON Schema 返回"的格式约束。
    /// </summary>
    /// <param name="schema">JSON Schema 定义。</param>
    /// <returns>格式约束。</returns>
    public static ResponseFormat WithJsonSchema(JsonElement schema) =>
        new() { Type = JsonSchemaType, JsonSchema = schema };
}
