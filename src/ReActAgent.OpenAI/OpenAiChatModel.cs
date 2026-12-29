using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.OpenAI.Dtos;
using ReActAgent.OpenAI.Streaming;

namespace ReActAgent.OpenAI;

/// <summary>
/// 基于 OpenAI 标准协议（<c>/v1/chat/completions</c>）的模型客户端实现。
/// </summary>
public sealed class OpenAiChatModel : IChatModel
{
    /// <summary>
    /// 由 <c>IHttpClientFactory</c> 使用的命名客户端标识。
    /// </summary>
    public const string HttpClientName = "openai";

    /// <summary>
    /// 错误响应体最多读取的字符数，避免把超长错误页写入异常信息。
    /// </summary>
    private const int MaxErrorBodyChars = 2000;

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private readonly HttpClient _httpClient;
    private readonly OpenAiOptions _options;
    private readonly ILogger<OpenAiChatModel> _logger;

    /// <summary>
    /// 使用给定的 HTTP 客户端与配置初始化模型客户端。
    /// </summary>
    /// <param name="httpClient">用于发起请求的 HTTP 客户端；本类不会释放它。</param>
    /// <param name="options">连接参数与默认采样参数。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public OpenAiChatModel(HttpClient httpClient, OpenAiOptions options, ILogger<OpenAiChatModel>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);

        _httpClient = httpClient;
        _options = options;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<OpenAiChatModel>.Instance;
    }

    /// <summary>
    /// 使用 HTTP 客户端工厂与配置初始化模型客户端。
    /// </summary>
    /// <param name="httpClientFactory">HTTP 客户端工厂；用于创建具名客户端，本类不会释放它。</param>
    /// <param name="options">连接参数与默认采样参数。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClientFactory"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public OpenAiChatModel(
        IHttpClientFactory httpClientFactory,
        IOptions<OpenAiOptions> options,
        ILogger<OpenAiChatModel>? logger = null)
        : this(
            (httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory)))
                .CreateClient(HttpClientName),
            (options ?? throw new ArgumentNullException(nameof(options))).Value,
            logger)
    {
    }

    /// <summary>
    /// 发起一次非流式的对话补全调用。
    /// </summary>
    /// <param name="request">补全请求，包含消息历史与可选的工具定义。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的请求。</param>
    /// <returns>模型返回的完整响应，包含生成内容、工具调用与 token 用量。</returns>
    /// <exception cref="ModelInvocationException">网络异常或服务端返回错误状态码时抛出。</exception>
    /// <exception cref="ProtocolException">响应体无法解析为约定的协议结构时抛出。</exception>
    public async Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var payload = OpenAiProtocolMapper.ToRequest(request with { Stream = false }, _options.Model, _options);

        using var response = await SendAsync(HttpMethod.Post, payload, ct).ConfigureAwait(false);
        await EnsureSuccessAsync(response, ct).ConfigureAwait(false);

        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        ChatCompletionResponseDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<ChatCompletionResponseDto>(body, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new ProtocolException(
                $"模型服务返回的响应体不是合法的 OpenAI 协议 JSON。模型：{_options.Model}。", ex);
        }

        if (dto is null)
        {
            throw new ProtocolException($"模型服务返回了空的响应体。模型：{_options.Model}。");
        }

        _logger.LogDebug(
            "模型调用完成。模型 {Model}，候选数 {Choices}，工具调用数 {ToolCalls}",
            _options.Model,
            dto.Choices.Count,
            dto.Choices.FirstOrDefault()?.Message?.ToolCalls?.Count ?? 0);

        return OpenAiProtocolMapper.ToResponse(dto);
    }

    /// <summary>
    /// 发起一次流式的对话补全调用，按增量片段产出结果。
    /// </summary>
    /// <param name="request">补全请求；流式开关会被强制置为 <see langword="true"/>。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的请求。</param>
    /// <returns>增量片段的异步序列；流被中断时序列以异常结束，不会提交半截消息。</returns>
    /// <exception cref="ModelInvocationException">网络异常或服务端返回错误状态码时抛出。</exception>
    /// <exception cref="ProtocolException">增量片段无法解析为约定的协议结构时抛出。</exception>
    public async IAsyncEnumerable<ChatResponseChunk> StreamAsync(
        ChatRequest request,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var payload = OpenAiProtocolMapper.ToRequest(request with { Stream = true }, _options.Model, _options);

        using var response = await SendAsync(HttpMethod.Post, payload, ct).ConfigureAwait(false);
        await EnsureSuccessAsync(response, ct).ConfigureAwait(false);

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

        await foreach (var data in SseStreamReader.ReadDataAsync(stream, ct).ConfigureAwait(false))
        {
            ChatCompletionResponseDto? dto;
            try
            {
                dto = JsonSerializer.Deserialize<ChatCompletionResponseDto>(data, SerializerOptions);
            }
            catch (JsonException ex)
            {
                throw new ProtocolException(
                    $"模型服务的流式分片不是合法的 OpenAI 协议 JSON。模型：{_options.Model}。", ex);
            }

            if (dto is null)
            {
                continue;
            }

            var chunk = OpenAiProtocolMapper.ToChunk(dto);
            if (chunk is not null)
            {
                yield return chunk;
            }
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, ChatCompletionRequestDto payload, CancellationToken ct)
    {
        var endpoint = $"{_options.BaseUrl.TrimEnd('/')}/chat/completions";

        try
        {
            using var request = new HttpRequestMessage(method, endpoint)
            {
                Content = JsonContent.Create(payload, options: SerializerOptions),
            };

            ApplyHeaders(request);

            return await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new ModelInvocationException(
                $"调用模型服务 {_options.BaseUrl} 失败：{ex.Message}", ex)
            {
                Model = _options.Model,
            };
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ModelInvocationException(
                $"调用模型服务超时（{_options.TimeoutSeconds} 秒）。模型：{_options.Model}。", ex)
            {
                Model = _options.Model,
            };
        }
    }

    private void ApplyHeaders(HttpRequestMessage request)
    {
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
    }

    private async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await ReadErrorBodyAsync(response, ct).ConfigureAwait(false);

        throw CreateStatusException(response.StatusCode, body);
    }

    private async Task<string> ReadErrorBodyAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return body.Length <= MaxErrorBodyChars ? body : body[..MaxErrorBodyChars];
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            // 读取错误页本身失败属于次要问题，不应掩盖真正的 HTTP 状态码。
            return string.Empty;
        }
    }

    private ModelInvocationException CreateStatusException(HttpStatusCode statusCode, string body)
    {
        var reason = statusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                "鉴权失败，请检查 API Key 是否正确、是否具备该模型的访问权限",
            HttpStatusCode.NotFound =>
                "地址或模型名不存在，请检查 BaseUrl 与 Model 配置",
            HttpStatusCode.TooManyRequests =>
                "触发服务端限流，可稍后重试",
            _ when (int)statusCode >= 500 =>
                "服务端内部错误，可重试",
            _ => "请求被服务端拒绝",
        };

        var detail = string.IsNullOrWhiteSpace(body) ? string.Empty : $" 响应体：{body}";

        return new ModelInvocationException(
            $"调用模型服务失败（HTTP {(int)statusCode} {statusCode}）：{reason}。模型：{_options.Model}。{detail}")
        {
            StatusCode = (int)statusCode,
            Model = _options.Model,
        };
    }
}
