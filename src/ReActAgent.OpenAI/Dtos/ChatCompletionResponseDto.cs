using System.Text.Json.Serialization;

namespace ReActAgent.OpenAI.Dtos;

/// <summary>
/// 对应 OpenAI 协议响应体 <c>chat/completions</c>。
/// </summary>
internal sealed class ChatCompletionResponseDto
{
    /// <summary>对应 <c>id</c>。</summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>对应 <c>model</c>。</summary>
    [JsonPropertyName("model")]
    public string? Model { get; set; }

    /// <summary>对应 <c>choices</c>。</summary>
    [JsonPropertyName("choices")]
    public List<ChoiceDto> Choices { get; set; } = [];

    /// <summary>对应 <c>usage</c>；服务端可能不返回。</summary>
    [JsonPropertyName("usage")]
    public UsageDto? Usage { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议响应体中的候选结果。
/// </summary>
internal sealed class ChoiceDto
{
    /// <summary>对应 <c>index</c>。</summary>
    [JsonPropertyName("index")]
    public int Index { get; set; }

    /// <summary>对应 <c>message</c>，非流式响应中存在。</summary>
    [JsonPropertyName("message")]
    public MessageDto? Message { get; set; }

    /// <summary>对应 <c>delta</c>，流式响应中存在。</summary>
    [JsonPropertyName("delta")]
    public DeltaDto? Delta { get; set; }

    /// <summary>对应 <c>finish_reason</c>。</summary>
    [JsonPropertyName("finish_reason")]
    public string? FinishReason { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议响应体中的 token 用量。
/// </summary>
internal sealed class UsageDto
{
    /// <summary>对应 <c>usage.prompt_tokens</c>。</summary>
    [JsonPropertyName("prompt_tokens")]
    public int PromptTokens { get; set; }

    /// <summary>对应 <c>usage.completion_tokens</c>。</summary>
    [JsonPropertyName("completion_tokens")]
    public int CompletionTokens { get; set; }

    /// <summary>对应 <c>usage.total_tokens</c>。</summary>
    [JsonPropertyName("total_tokens")]
    public int TotalTokens { get; set; }

    /// <summary>对应 <c>usage.prompt_tokens_details</c>；部分服务商不返回该字段。</summary>
    [JsonPropertyName("prompt_tokens_details")]
    public PromptTokensDetailsDto? PromptTokensDetails { get; set; }

    /// <summary>对应 <c>usage.completion_tokens_details</c>；部分服务商不返回该字段。</summary>
    [JsonPropertyName("completion_tokens_details")]
    public CompletionTokensDetailsDto? CompletionTokensDetails { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议中的输入 token 明细。
/// </summary>
internal sealed class PromptTokensDetailsDto
{
    /// <summary>对应 <c>usage.prompt_tokens_details.cached_tokens</c>。</summary>
    [JsonPropertyName("cached_tokens")]
    public int CachedTokens { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议中的输出 token 明细。
/// </summary>
internal sealed class CompletionTokensDetailsDto
{
    /// <summary>对应 <c>usage.completion_tokens_details.reasoning_tokens</c>。</summary>
    [JsonPropertyName("reasoning_tokens")]
    public int ReasoningTokens { get; set; }
}
