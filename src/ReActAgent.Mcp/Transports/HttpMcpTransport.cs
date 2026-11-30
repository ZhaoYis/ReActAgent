using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ReActAgent.Abstractions.Exceptions;

namespace ReActAgent.Mcp.Transports;

/// <summary>
/// 通过 HTTP 传输 MCP 消息。
/// </summary>
/// <remarks>
/// 兼容两种服务端响应：直接返回 JSON，以及以 <c>text/event-stream</c> 返回 SSE。
/// 后者只取第一个携带 JSON-RPC 响应的 <c>data:</c> 事件。
/// </remarks>
public sealed class HttpMcpTransport : IMcpTransport
{
    private static readonly HttpClient SharedClient = new()
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private readonly McpServerOptions _options;
    private readonly HttpClient _client;
    private readonly SemaphoreSlim _messageAvailable = new(0);
    private readonly Queue<string> _messages = new();
    private readonly Lock _messageGate = new();

    /// <summary>
    /// 使用给定的服务器配置初始化传输通道。
    /// </summary>
    /// <param name="options">服务器配置，包含端点地址。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public HttpMcpTransport(McpServerOptions options)
        : this(options, SharedClient)
    {
    }

    /// <summary>
    /// 使用给定的服务器配置与 HTTP 客户端初始化传输通道。
    /// </summary>
    /// <param name="options">服务器配置，包含端点地址。</param>
    /// <param name="client">发起请求的 HTTP 客户端；由调用方负责其生命周期。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public HttpMcpTransport(McpServerOptions options, HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(client);

        _options = options;
        _client = client;
    }

    /// <summary>
    /// 建立连接。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的连接建立。</param>
    /// <returns>表示异步连接操作的任务。</returns>
    /// <exception cref="McpException">未配置地址时抛出。</exception>
    public Task ConnectAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Url))
        {
            throw new McpException("http 传输必须配置 Url。", _options.Name);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 发送一条 JSON-RPC 消息。
    /// </summary>
    /// <param name="message">待发送的 JSON 文本。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的发送。</param>
    /// <returns>表示异步发送操作的任务。</returns>
    /// <exception cref="McpException">请求失败时抛出。</exception>
    public async Task SendAsync(string message, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Url))
        {
            throw new McpException("http 传输必须配置 Url。", _options.Name);
        }

        using var content = new StringContent(message, Encoding.UTF8, "application/json");

        // Accept 属于请求头而不是内容头：服务端可能用 JSON 或 SSE 两种形态应答。
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_options.Url))
        {
            Content = content,
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds)));

        try
        {
            using var response = await _client
                .SendAsync(request, timeoutSource.Token)
                .ConfigureAwait(false);

            var body = await response.Content.ReadAsStringAsync(timeoutSource.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new McpException(
                    $"MCP 服务器返回 HTTP {(int)response.StatusCode}：{Truncate(body)}",
                    _options.Name);
            }

            var payload = ExtractMessage(body);
            if (payload is not null)
            {
                lock (_messageGate)
                {
                    _messages.Enqueue(payload);
                }

                _messageAvailable.Release();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw new McpException($"MCP 请求超时（{_options.TimeoutSeconds} 秒）。", _options.Name);
        }
        catch (HttpRequestException ex)
        {
            throw new McpException($"MCP 请求失败：{ex.Message}", ex);
        }
    }

    /// <summary>
    /// 接收一条 JSON-RPC 消息。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的接收。</param>
    /// <returns>收到的 JSON 文本。</returns>
    /// <remarks>
    /// HTTP 传输是请求-响应模式：响应随 <see cref="SendAsync"/> 一并到达，
    /// 这里把它放入队列并阻塞等待读取，从而与 stdio 传输保持一致的接口语义。
    /// </remarks>
    public async Task<string?> ReceiveAsync(CancellationToken ct = default)
    {
        await _messageAvailable.WaitAsync(ct).ConfigureAwait(false);

        lock (_messageGate)
        {
            return _messages.Count > 0 ? _messages.Dequeue() : null;
        }
    }

    /// <summary>
    /// 释放资源。
    /// </summary>
    public ValueTask DisposeAsync()
    {
        _messageAvailable.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 从响应体中提取 JSON-RPC 消息。
    /// </summary>
    /// <param name="body">响应体文本。</param>
    /// <returns>提取到的 JSON 文本；无法识别时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 服务端可能直接返回 JSON，也可能以 SSE 形式把响应放在 <c>data:</c> 事件里，
    /// 两种形态都要能处理。
    /// </remarks>
    private static string? ExtractMessage(string body)
    {
        var trimmed = body.TrimStart();

        if (trimmed.StartsWith('{'))
        {
            return trimmed;
        }

        foreach (var line in body.Split('\n'))
        {
            var candidate = line.Trim();
            if (!candidate.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var data = candidate["data:".Length..].Trim();
            if (data.Length == 0 || data == "[DONE]")
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(data);
                return data;
            }
            catch (JsonException)
            {
                continue;
            }
        }

        return null;
    }

    private static string Truncate(string text) =>
        text.Length <= 500 ? text : string.Concat(text.AsSpan(0, 500), "…");
}
