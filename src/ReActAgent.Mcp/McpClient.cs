using System.Text.Json;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions.Exceptions;

namespace ReActAgent.Mcp;

/// <summary>
/// MCP 协议客户端，负责 JSON-RPC 2.0 的请求-响应编排。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>本类只关心协议语义（初始化、列工具、调工具），
/// 消息如何收发由 <see cref="IMcpTransport"/> 决定。</para>
/// <para><b>线程安全：</b>本类通过请求 id 匹配响应，
/// 因此可安全地并发发起多个调用。</para>
/// <para><b>失败语义：</b>服务端返回 JSON-RPC 错误时抛出
/// <see cref="McpException"/>；传输层异常原样上抛。</para>
/// </remarks>
public sealed class McpClient : IAsyncDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IMcpTransport _transport;
    private readonly string _serverName;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private readonly Dictionary<int, TaskCompletionSource<JsonRpcResponse>> _pending = [];
    private readonly Lock _pendingGate = new();
    private readonly CancellationTokenSource _readerCts = new();
    private Task? _readerTask;
    private int _nextId;
    private bool _initialized;
    private bool _disposed;

    /// <summary>
    /// 使用给定的传输通道与服务器名称初始化客户端。
    /// </summary>
    /// <param name="transport">消息传输通道。</param>
    /// <param name="serverName">服务器名称，用于日志与错误信息。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="transport"/> 为 <see langword="null"/> 时抛出。</exception>
    public McpClient(IMcpTransport transport, string serverName, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(transport);

        _transport = transport;
        _serverName = serverName;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    }

    /// <summary>
    /// 获取服务器名称。
    /// </summary>
    public string ServerName => _serverName;

    /// <summary>
    /// 执行 MCP 初始化握手。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的初始化。</param>
    /// <returns>表示异步初始化操作的任务。</returns>
    /// <exception cref="McpException">初始化被服务端拒绝时抛出。</exception>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _transport.ConnectAsync(ct).ConfigureAwait(false);

        // 读取循环必须先于请求启动：响应只由读取循环派发，
        // 若先等待响应再启动循环，初始化请求将永远等不到应答而挂起。
        _readerTask = Task.Run(() => ReadLoopAsync(_readerCts.Token), CancellationToken.None);

        var result = await SendAsync(
            "initialize",
            new
            {
                protocolVersion = McpProtocol.DefaultProtocolVersion,
                capabilities = new { tools = new { } },
                clientInfo = new { name = "ReActAgent-Demo", version = "0.1.0" },
            },
            ct).ConfigureAwait(false);

        // 握手完成后必须发送 initialized 通知，否则服务端不会开放工具列表。
        await NotifyAsync("notifications/initialized", null, ct).ConfigureAwait(false);

        _initialized = true;
        _logger.LogDebug("MCP 服务器 {Server} 初始化完成，协议版本 {Version}。", _serverName, result.ValueKind);
    }

    /// <summary>
    /// 列出服务器提供的全部工具。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的调用。</param>
    /// <returns>工具描述符集合。</returns>
    /// <exception cref="McpException">服务端返回错误时抛出。</exception>
    public async Task<IReadOnlyList<McpToolDescriptor>> ListToolsAsync(CancellationToken ct = default)
    {
        EnsureInitialized();

        var result = await SendAsync("tools/list", null, ct).ConfigureAwait(false);

        if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("tools", out var toolsElement)
            || toolsElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var descriptors = new List<McpToolDescriptor>();

        foreach (var tool in toolsElement.EnumerateArray())
        {
            var name = tool.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var description = tool.TryGetProperty("description", out var descriptionElement)
                ? descriptionElement.GetString() ?? string.Empty
                : string.Empty;

            var schema = tool.TryGetProperty("inputSchema", out var schemaElement)
                ? schemaElement.Clone()
                : CreateEmptySchema();

            descriptors.Add(new McpToolDescriptor(name, description, schema));
        }

        return descriptors;
    }

    /// <summary>
    /// 调用服务器上的一个工具。
    /// </summary>
    /// <param name="toolName">服务器侧的工具名。</param>
    /// <param name="argumentsJson">参数 JSON 文本。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的调用。</param>
    /// <returns>工具返回的内容文本。</returns>
    /// <exception cref="McpException">服务端返回错误或结果为空时抛出。</exception>
    public async Task<string> CallToolAsync(string toolName, string argumentsJson, CancellationToken ct = default)
    {
        EnsureInitialized();

        var result = await SendAsync(
            "tools/call",
            new
            {
                name = toolName,
                arguments = ParseArguments(argumentsJson),
            },
            ct).ConfigureAwait(false);

        if (result.ValueKind == JsonValueKind.Object && result.TryGetProperty("content", out var content)
            && content.ValueKind == JsonValueKind.Array)
        {
            var parts = new List<string>();

            foreach (var item in content.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("text", out var text)
                    && text.ValueKind == JsonValueKind.String)
                {
                    parts.Add(text.GetString() ?? string.Empty);
                }
            }

            if (parts.Count > 0)
            {
                return string.Join(Environment.NewLine, parts);
            }
        }

        return result.GetRawText();
    }

    /// <summary>
    /// 释放传输通道与内部资源。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        await _readerCts.CancelAsync().ConfigureAwait(false);

        foreach (var pending in _pending.Values)
        {
            pending.TrySetCanceled();
        }

        _pending.Clear();
        _sendGate.Dispose();

        if (_readerTask is not null)
        {
            try
            {
                await _readerTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // 读取循环因释放而取消属于预期行为。
            }

            _readerTask = null;
        }

        await _transport.DisposeAsync().ConfigureAwait(false);
    }

    private static JsonElement ParseArguments(string argumentsJson)
    {
        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            return CreateEmptySchema();
        }

        try
        {
            using var document = JsonDocument.Parse(argumentsJson);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            // 参数不是合法 JSON 时传空对象，让服务端自己报参数错误——错误信息更准确。
            return CreateEmptySchema();
        }
    }

    private static JsonElement CreateEmptySchema()
    {
        using var document = JsonDocument.Parse("{}");
        return document.RootElement.Clone();
    }

    private void EnsureInitialized()
    {
        if (!_initialized)
        {
            throw new McpException($"MCP 服务器 {_serverName} 尚未初始化，请先调用 InitializeAsync。");
        }
    }

    private async Task<JsonElement> SendAsync(string method, object? parameters, CancellationToken ct)
    {
        int id;
        TaskCompletionSource<JsonRpcResponse> completion;

        lock (_pendingGate)
        {
            id = ++_nextId;
            completion = new TaskCompletionSource<JsonRpcResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = completion;
        }

        try
        {
            var request = new JsonRpcRequest
            {
                Id = id,
                Method = method,
                Params = parameters is null ? null : JsonSerializer.SerializeToElement(parameters, SerializerOptions),
            };

            await _sendGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                await _transport
                    .SendAsync(JsonSerializer.Serialize(request, SerializerOptions), ct)
                    .ConfigureAwait(false);
            }
            finally
            {
                _sendGate.Release();
            }

            var response = await completion.Task.WaitAsync(ct).ConfigureAwait(false);

            if (response.Error is not null)
            {
                throw new McpException(
                    $"MCP 服务器 {_serverName} 调用 {method} 失败（{response.Error.Code}）：{response.Error.Message}",
                    _serverName);
            }

            return response.Result ?? default;
        }
        finally
        {
            lock (_pendingGate)
            {
                _pending.Remove(id);
            }
        }
    }

    private async Task NotifyAsync(string method, object? parameters, CancellationToken ct)
    {
        var notification = new JsonRpcNotification
        {
            Method = method,
            Params = parameters is null ? null : JsonSerializer.SerializeToElement(parameters, SerializerOptions),
        };

        await _sendGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _transport
                .SendAsync(JsonSerializer.Serialize(notification, SerializerOptions), ct)
                .ConfigureAwait(false);
        }
        finally
        {
            _sendGate.Release();
        }
    }

    /// <summary>
    /// 持续读取服务端消息并派发给等待中的请求。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止读取循环。</param>
    private async Task ReadLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            string? message;

            try
            {
                message = await _transport.ReceiveAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "读取 MCP 服务器 {Server} 的消息失败。", _serverName);
                return;
            }

            if (message is null)
            {
                // 连接已关闭：唤醒所有等待中的请求，让它们以失败结束而不是永久挂起。
                FailPending(new McpException($"MCP 服务器 {_serverName} 的连接已关闭。", _serverName));
                return;
            }

            HandleMessage(message);
        }
    }

    private void FailPending(Exception exception)
    {
        TaskCompletionSource<JsonRpcResponse>[] pending;

        lock (_pendingGate)
        {
            pending = _pending.Values.ToArray();
            _pending.Clear();
        }

        foreach (var completion in pending)
        {
            completion.TrySetException(exception);
        }
    }

    /// <summary>
    /// 处理一条收到的 JSON-RPC 消息，把它派发给等待中的请求。
    /// </summary>
    /// <param name="message">收到的 JSON 文本。</param>
    internal void HandleMessage(string message)
    {
        JsonRpcResponse? response;

        try
        {
            response = JsonSerializer.Deserialize<JsonRpcResponse>(message, SerializerOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "MCP 服务器 {Server} 返回了无法解析的消息。", _serverName);
            return;
        }

        if (response?.Id is not int id)
        {
            // 没有 id 的消息是服务端主动推送的通知，当前无需处理。
            return;
        }

        TaskCompletionSource<JsonRpcResponse>? completion;
        lock (_pendingGate)
        {
            _pending.TryGetValue(id, out completion);
        }

        completion?.TrySetResult(response);
    }
}
