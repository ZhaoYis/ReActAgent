using System.Text.Json.Serialization;

namespace ReActAgent.OpenAI.Dtos;

/// <summary>
/// 对应 OpenAI 协议请求体 <c>/v1/embeddings</c>。
/// </summary>
internal sealed class EmbeddingRequestDto
{
    /// <summary>对应 <c>model</c>。</summary>
    [JsonPropertyName("model")]
    public string Model { get; set; } = string.Empty;

    /// <summary>对应 <c>input</c>，待向量化的文本数组。</summary>
    [JsonPropertyName("input")]
    public List<string> Input { get; set; } = [];

    /// <summary>对应 <c>encoding_format</c>，固定使用 float 数组。</summary>
    [JsonPropertyName("encoding_format")]
    public string EncodingFormat { get; set; } = "float";
}

/// <summary>
/// 对应 OpenAI 协议响应体 <c>/v1/embeddings</c>。
/// </summary>
internal sealed class EmbeddingResponseDto
{
    /// <summary>对应 <c>data</c>，每个元素包含一个向量。</summary>
    [JsonPropertyName("data")]
    public List<EmbeddingDataDto> Data { get; set; } = [];

    /// <summary>对应 <c>model</c>。</summary>
    [JsonPropertyName("model")]
    public string? Model { get; set; }
}

/// <summary>
/// 对应 OpenAI 协议响应体中的单条向量数据。
/// </summary>
internal sealed class EmbeddingDataDto
{
    /// <summary>对应 <c>embedding</c>，即向量本身。</summary>
    [JsonPropertyName("embedding")]
    public List<float> Embedding { get; set; } = [];

    /// <summary>对应 <c>index</c>，向量在输入数组中的位置。</summary>
    [JsonPropertyName("index")]
    public int Index { get; set; }
}
