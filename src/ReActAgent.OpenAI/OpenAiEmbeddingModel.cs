using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.OpenAI.Dtos;

namespace ReActAgent.OpenAI;

/// <summary>
/// 基于 OpenAI 标准协议（<c>/v1/embeddings</c>）的向量化实现。
/// </summary>
/// <remarks>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// <para><b>资源所有权：</b>本类不持有也不释放 <see cref="HttpClient"/>，
/// 该客户端由 <c>IHttpClientFactory</c> 管理。</para>
/// <para><b>失败语义：</b>服务端返回错误状态码时抛出
/// <see cref="ModelInvocationException"/> 并附带状态码，
/// 响应体无法解析时抛出 <see cref="ProtocolException"/>。</para>
/// </remarks>
public sealed class OpenAiEmbeddingModel : IEmbeddingModel
{
    /// <summary>
    /// 由 <c>IHttpClientFactory</c> 使用的命名客户端标识。
    /// </summary>
    public const string HttpClientName = "openai-embedding";

    /// <summary>
    /// 错误响应体最多读取的字符数，避免把超长错误页写入异常信息。
    /// </summary>
    private const int MaxErrorBodyChars = 2000;

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _httpClient;
    private readonly OpenAiEmbeddingOptions _options;
    private readonly ILogger<OpenAiEmbeddingModel> _logger;

    /// <summary>
    /// 使用给定的 HTTP 客户端与配置初始化向量化实现。
    /// </summary>
    /// <param name="httpClient">用于发起请求的 HTTP 客户端；本类不会释放它。</param>
    /// <param name="options">连接参数；其中的 <see cref="OpenAiEmbeddingOptions.Model"/> 需指向嵌入模型。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public OpenAiEmbeddingModel(
        HttpClient httpClient,
        OpenAiEmbeddingOptions options,
        ILogger<OpenAiEmbeddingModel>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);

        _httpClient = httpClient;
        _options = options;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<OpenAiEmbeddingModel>.Instance;
    }

    /// <summary>
    /// 把若干段文本转换为向量。
    /// </summary>
    /// <param name="texts">待转换的文本；为空时返回空集合。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的请求。</param>
    /// <returns>与输入一一对应的向量集合，顺序与输入一致。</returns>
    /// <exception cref="ModelInvocationException">网络异常或服务端返回错误状态码时抛出。</exception>
    /// <exception cref="ProtocolException">响应体无法解析为约定的协议结构时抛出。</exception>
    public async Task<IReadOnlyList<float[]>> EmbedAsync(
        IReadOnlyList<string> texts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(texts);

        if (texts.Count == 0)
        {
            return [];
        }

        var payload = new EmbeddingRequestDto
        {
            Model = _options.Model,
            Input = [.. texts],
        };

        using var response = await SendAsync(payload, ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var body = await ReadErrorBodyAsync(response, ct).ConfigureAwait(false);

            throw new ModelInvocationException(
                $"调用嵌入模型服务失败（HTTP {(int)response.StatusCode} {response.StatusCode}）。模型：{_options.Model}。{body}")
            {
                StatusCode = (int)response.StatusCode,
                Model = _options.Model,
            };
        }

        var raw = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        EmbeddingResponseDto? dto;

        try
        {
            dto = JsonSerializer.Deserialize<EmbeddingResponseDto>(raw, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new ProtocolException(
                $"嵌入模型服务返回的响应体不是合法的 OpenAI 协议 JSON。模型：{_options.Model}。", ex);
        }

        if (dto is null)
        {
            throw new ProtocolException($"嵌入模型服务返回了空的响应体。模型：{_options.Model}。");
        }

        if (dto.Data.Count != texts.Count)
        {
            throw new ProtocolException(
                $"嵌入模型服务返回的向量数量（{dto.Data.Count}）与输入数量（{texts.Count}）不一致。模型：{_options.Model}。");
        }

        // 服务端用 index 标明向量对应的输入位置：按它排序，不能依赖返回顺序。
        var ordered = dto.Data.OrderBy(item => item.Index).Select(item => item.Embedding.ToArray()).ToList();

        _logger.LogDebug("向量化完成。模型 {Model}，输入数 {Count}", _options.Model, texts.Count);

        return ordered;
    }

    /// <summary>
    /// 发起向量化请求。
    /// </summary>
    private async Task<HttpResponseMessage> SendAsync(EmbeddingRequestDto payload, CancellationToken ct)
    {
        var endpoint = $"{_options.BaseUrl.TrimEnd('/')}/embeddings";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(payload, options: SerializerOptions),
            };

            if (!string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                request.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.ApiKey);
            }

            if (!string.IsNullOrWhiteSpace(_options.Organization))
            {
                request.Headers.TryAddWithoutValidation("OpenAI-Organization", _options.Organization);
            }

            foreach (var (name, value) in _options.ExtraHeaders)
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }

            return await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new ModelInvocationException(
                $"调用嵌入模型服务 {_options.BaseUrl} 失败：{ex.Message}", ex)
            {
                Model = _options.Model,
            };
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ModelInvocationException(
                $"调用嵌入模型服务超时（{_options.TimeoutSeconds} 秒）。模型：{_options.Model}。", ex)
            {
                Model = _options.Model,
            };
        }
    }

    /// <summary>
    /// 读取错误响应体，最多保留前若干个字符。
    /// </summary>
    private async Task<string> ReadErrorBodyAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var trimmed = body.Length <= MaxErrorBodyChars ? body : body[..MaxErrorBodyChars];

            return string.IsNullOrWhiteSpace(trimmed) ? string.Empty : $" 响应体：{trimmed}";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return string.Empty;
        }
    }
}
