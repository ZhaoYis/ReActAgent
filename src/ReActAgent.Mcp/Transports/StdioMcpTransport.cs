using System.Diagnostics;
using System.Text;
using ReActAgent.Abstractions.Exceptions;

namespace ReActAgent.Mcp.Transports;

/// <summary>
/// 通过子进程标准输入输出传输 MCP 消息。
/// </summary>
/// <remarks>
/// MCP 的 stdio 传输使用按行分隔的 JSON：每条消息一行 JSON，以换行结尾。
/// 本实现不经过 shell，因此命令中的管道与重定向都不会生效。
/// </remarks>
public sealed class StdioMcpTransport : IMcpTransport
{
    private readonly McpServerOptions _options;
    private Process? _process;
    private Task? _readerTask;

    /// <summary>
    /// 使用给定的服务器配置初始化传输通道。
    /// </summary>
    /// <param name="options">服务器配置，包含可执行文件路径与参数。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public StdioMcpTransport(McpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
    }

    /// <summary>
    /// 启动子进程并建立连接。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的连接建立。</param>
    /// <returns>表示异步连接操作的任务。</returns>
    /// <exception cref="McpException">可执行文件缺失或启动失败时抛出。</exception>
    public Task ConnectAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Command))
        {
            throw new McpException("stdio 传输必须配置 Command。", _options.Name);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = _options.Command,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var argument in _options.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var (key, value) in _options.Environment)
        {
            startInfo.Environment[key] = value;
        }

        try
        {
            _process = Process.Start(startInfo)
                ?? throw new McpException($"无法启动 MCP 服务器进程：{_options.Command}", _options.Name);
        }
        catch (Exception ex)
        {
            throw new McpException($"启动 MCP 服务器进程失败：{ex.Message}", ex);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 发送一条 JSON-RPC 消息。
    /// </summary>
    /// <param name="message">待发送的 JSON 文本。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的发送。</param>
    /// <returns>表示异步发送操作的任务。</returns>
    /// <exception cref="McpException">进程未启动或写入失败时抛出。</exception>
    public async Task SendAsync(string message, CancellationToken ct = default)
    {
        var process = _process
            ?? throw new McpException("MCP 进程尚未启动。", _options.Name);

        try
        {
            await process.StandardInput.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
            await process.StandardInput.FlushAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new McpException($"向 MCP 服务器写入消息失败：{ex.Message}", ex);
        }
    }

    /// <summary>
    /// 接收一条 JSON-RPC 消息。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的接收。</param>
    /// <returns>收到的 JSON 文本；进程结束时返回 <see langword="null"/>。</returns>
    public async Task<string?> ReceiveAsync(CancellationToken ct = default)
    {
        var process = _process
            ?? throw new McpException("MCP 进程尚未启动。", _options.Name);

        var line = await process.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(line) ? null : line;
    }

    /// <summary>
    /// 终止子进程并释放资源。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        var process = _process;
        _process = null;

        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // 进程已退出。
        }
        catch (NotSupportedException)
        {
            // 平台不支持终止进程树。
        }
        finally
        {
            process.Dispose();
        }

        if (_readerTask is not null)
        {
            await _readerTask.ConfigureAwait(false);
            _readerTask = null;
        }
    }
}
