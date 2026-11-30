namespace ReActAgent.Mcp;

/// <summary>
/// 抽象 MCP 消息的传输通道。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现按 JSON-RPC 2.0 的消息边界收发完整的 JSON 文本，
/// 不负责解析消息内容；一次 <see cref="ReceiveAsync"/> 返回一条完整消息。</para>
/// <para><b>生命周期：</b>实现持有外部资源（子进程或 HTTP 连接），
/// 使用方必须在结束时调用 <see cref="IAsyncDisposable.DisposeAsync"/>。</para>
/// </remarks>
public interface IMcpTransport : IAsyncDisposable
{
    /// <summary>
    /// 建立连接。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的连接建立。</param>
    /// <returns>表示异步连接操作的任务。</returns>
    Task ConnectAsync(CancellationToken ct = default);

    /// <summary>
    /// 发送一条 JSON-RPC 消息。
    /// </summary>
    /// <param name="message">待发送的 JSON 文本。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的发送。</param>
    /// <returns>表示异步发送操作的任务。</returns>
    Task SendAsync(string message, CancellationToken ct = default);

    /// <summary>
    /// 接收一条 JSON-RPC 消息。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的接收。</param>
    /// <returns>收到的 JSON 文本；连接已关闭时返回 <see langword="null"/>。</returns>
    Task<string?> ReceiveAsync(CancellationToken ct = default);
}
