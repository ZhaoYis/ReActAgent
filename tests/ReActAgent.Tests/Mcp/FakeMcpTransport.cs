using System.Text.Json;
using ReActAgent.Mcp;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 可编程的 MCP 传输替身。
/// </summary>
/// <remarks>
/// 按 JSON-RPC 方法名应答，无需真实服务器即可驱动 <see cref="McpClient"/> 的完整协议流程。
/// </remarks>
public sealed class FakeMcpTransport : IMcpTransport
{
    private readonly Queue<string> _inbound = new();
    private readonly SemaphoreSlim _available = new(0);
    private readonly Lock _gate = new();
    private bool _closed;

    /// <summary>
    /// 获取已发送的 JSON-RPC 消息文本。
    /// </summary>
    public List<string> SentMessages { get; } = [];

    /// <summary>
    /// 获取已发送消息对应的 JSON-RPC 方法名序列。
    /// </summary>
    public List<string> SentMethods { get; } = [];

    /// <summary>
    /// 获取连接是否已建立。
    /// </summary>
    public bool Connected { get; private set; }

    /// <summary>
    /// 获取通道是否已释放。
    /// </summary>
    public bool Disposed { get; private set; }

    /// <summary>
    /// 获取或设置应答逻辑；入参是收到的请求 JSON，返回响应 JSON 或 <see langword="null"/> 表示不应答。
    /// </summary>
    public Func<string, string?>? Responder { get; set; }

    /// <summary>
    /// 建立连接。
    /// </summary>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步连接操作的任务。</returns>
    public Task ConnectAsync(CancellationToken ct = default)
    {
        Connected = true;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 发送一条消息并按应答逻辑回填响应。
    /// </summary>
    /// <param name="message">待发送的 JSON 文本。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步发送操作的任务。</returns>
    public Task SendAsync(string message, CancellationToken ct = default)
    {
        lock (_gate)
        {
            SentMessages.Add(message);
            SentMethods.Add(ReadMethod(message));
        }

        var response = Responder?.Invoke(message);
        if (response is not null)
        {
            lock (_gate)
            {
                _inbound.Enqueue(response);
            }

            _available.Release();
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 接收一条消息。
    /// </summary>
    /// <param name="ct">取消令牌。</param>
    /// <returns>收到的 JSON 文本；通道关闭时返回 <see langword="null"/>。</returns>
    public async Task<string?> ReceiveAsync(CancellationToken ct = default)
    {
        await _available.WaitAsync(ct).ConfigureAwait(false);

        lock (_gate)
        {
            if (_closed)
            {
                return null;
            }

            return _inbound.Count > 0 ? _inbound.Dequeue() : null;
        }
    }

    /// <summary>
    /// 主动关闭连接，使挂起的请求以失败结束。
    /// </summary>
    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
        }

        _available.Release();
    }

    /// <summary>
    /// 释放通道。
    /// </summary>
    /// <returns>表示异步释放操作的值任务。</returns>
    public ValueTask DisposeAsync()
    {
        Disposed = true;
        _available.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 构造一条成功响应。
    /// </summary>
    /// <param name="id">对应的请求标识。</param>
    /// <param name="result">结果对象。</param>
    /// <returns>响应 JSON 文本。</returns>
    public static string Success(int id, object result) =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result });

    /// <summary>
    /// 构造一条错误响应。
    /// </summary>
    /// <param name="id">对应的请求标识。</param>
    /// <param name="code">错误码。</param>
    /// <param name="message">错误说明。</param>
    /// <returns>响应 JSON 文本。</returns>
    public static string Failure(int id, int code, string message) =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", id, error = new { code, message } });

    /// <summary>
    /// 读取请求中的方法名。
    /// </summary>
    /// <param name="message">请求 JSON 文本。</param>
    /// <returns>方法名；解析失败时返回空字符串。</returns>
    private static string ReadMethod(string message)
    {
        try
        {
            using var document = JsonDocument.Parse(message);
            return document.RootElement.TryGetProperty("method", out var method)
                ? method.GetString() ?? string.Empty
                : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }
}
