using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReActAgent.Mcp;

/// <summary>
/// MCP 使用的 JSON-RPC 2.0 消息结构。
/// </summary>
internal static class McpProtocol
{
    public const string JsonRpcVersion = "2.0";

    public const string DefaultProtocolVersion = "2024-11-05";
}

/// <summary>
/// 对应 JSON-RPC 2.0 的请求消息。
/// </summary>
internal sealed class JsonRpcRequest
{
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; set; } = McpProtocol.JsonRpcVersion;

    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("method")]
    public string Method { get; set; } = string.Empty;

    [JsonPropertyName("params")]
    public JsonElement? Params { get; set; }
}

/// <summary>
/// 对应 JSON-RPC 2.0 的通知消息（无 id，不需要响应）。
/// </summary>
internal sealed class JsonRpcNotification
{
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; set; } = McpProtocol.JsonRpcVersion;

    [JsonPropertyName("method")]
    public string Method { get; set; } = string.Empty;

    [JsonPropertyName("params")]
    public JsonElement? Params { get; set; }
}

/// <summary>
/// 对应 JSON-RPC 2.0 的响应消息。
/// </summary>
internal sealed class JsonRpcResponse
{
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; set; } = McpProtocol.JsonRpcVersion;

    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("result")]
    public JsonElement? Result { get; set; }

    [JsonPropertyName("error")]
    public JsonRpcError? Error { get; set; }
}

/// <summary>
/// 对应 JSON-RPC 2.0 的错误结构。
/// </summary>
internal sealed class JsonRpcError
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("data")]
    public JsonElement? Data { get; set; }
}
