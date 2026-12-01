using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using SdkMcpClient = ModelContextProtocol.Client.McpClient;
using SdkMcpException = ModelContextProtocol.McpException;

namespace ReActAgent.Mcp;

/// <summary>
/// MCP 协议客户端，负责与服务器的握手、列工具与调工具。
/// </summary>
/// <remarks>
/// <para>职责边界：本类是适配层——协议细节由官方 MCP SDK 承担
/// （版本协商、会话管理、分页、重连），本类只负责三件事：
/// 建立连接、把 SDK 的工具描述映射为 <see cref="McpToolDescriptor"/>、
/// 把 SDK 的异常与结果映射为本项目的契约。</para>
/// <para>线程安全：连接建立通过信号量串行化，连接完成后可并发调用工具。</para>
/// <para>失败语义：SDK 抛出的异常统一转换为 <see cref="McpException"/>；
/// 传输层异常原样上抛；取消原样上抛，不被转换成错误结果。</para>
/// </remarks>
public sealed class McpClient : IAsyncDisposable
{
    private readonly IClientTransport _transport;
    private readonly string _serverName;
    private readonly TimeSpan? _initializationTimeout;
    private readonly ILogger _logger;
    private readonly ILoggerFactory? _loggerFactory;
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private SdkMcpClient? _client;
    private bool _disposed;

    /// <summary>
    /// 使用给定的服务器配置初始化客户端。
    /// </summary>
    /// <param name="options">服务器配置，包含传输方式与连接参数。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <param name="loggerFactory">可选的日志工厂；提供后 SDK 内部的日志也会被记录。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="McpException">配置缺失或传输方式不受支持时抛出。</exception>
    public McpClient(McpServerOptions options, ILogger? logger = null, ILoggerFactory? loggerFactory = null)
        : this(
            CreateTransport(options),
            options.Name,
            logger,
            loggerFactory,
            TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds)))
    {
    }

    /// <summary>
    /// 使用给定的传输通道与服务器名称初始化客户端。
    /// </summary>
    /// <param name="transport">SDK 传输通道。</param>
    /// <param name="serverName">服务器名称，用于日志与错误信息。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <param name="loggerFactory">可选的日志工厂。</param>
    /// <param name="initializationTimeout">可选的握手超时；为 <see langword="null"/> 时沿用 SDK 默认值。</param>
    /// <exception cref="ArgumentNullException"><paramref name="transport"/> 为 <see langword="null"/> 时抛出。</exception>
    internal McpClient(
        IClientTransport transport,
        string serverName,
        ILogger? logger = null,
        ILoggerFactory? loggerFactory = null,
        TimeSpan? initializationTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentException.ThrowIfNullOrWhiteSpace(serverName);

        _transport = transport;
        _serverName = serverName;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        _loggerFactory = loggerFactory;
        _initializationTimeout = initializationTimeout;
    }

    /// <summary>
    /// 获取服务器名称。
    /// </summary>
    public string ServerName => _serverName;

    /// <summary>
    /// 获取握手超时；为 <see langword="null"/> 时表示沿用 SDK 默认值。
    /// </summary>
    /// <remarks>
    /// 仅供单元测试断言配置是否真正接线到握手阶段。
    /// </remarks>
    internal TimeSpan? InitializationTimeout => _initializationTimeout;

    /// <summary>
    /// 建立连接并完成 MCP 初始化握手。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的连接建立。</param>
    /// <returns>表示异步初始化操作的任务。</returns>
    /// <remarks>
    /// 本方法可重复调用：只有第一次会真正建立连接。
    /// </remarks>
    /// <exception cref="McpException">初始化被服务端拒绝时抛出。</exception>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_client is not null)
        {
            return;
        }

        await _connectGate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (_client is not null)
            {
                return;
            }

            // 握手由 SDK 完成：包含 initialize 请求与 initialized 通知。
            var clientOptions = _initializationTimeout is null
                ? null
                : new McpClientOptions { InitializationTimeout = _initializationTimeout.Value };

            _client = await SdkMcpClient
                .CreateAsync(_transport, clientOptions, loggerFactory: _loggerFactory, ct)
                .ConfigureAwait(false);

            _logger.LogDebug("MCP 服务器 {Server} 初始化完成。", _serverName);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SdkMcpException ex)
        {
            throw new McpException(
                $"MCP 服务器 {_serverName} 初始化失败：{ex.Message}",
                ex,
                _serverName);
        }
        catch (Exception ex) when (ex is HttpRequestException or ClientTransportClosedException or IOException or TimeoutException)
        {
            // TimeoutException 是 SDK 在初始化超时时抛出的，同样归一为 McpException，
            // 否则调用方要同时处理两种异常类型。
            throw new McpException(
                $"MCP 服务器 {_serverName} 连接失败：{ex.Message}",
                ex,
                _serverName);
        }
        finally
        {
            _connectGate.Release();
        }
    }

    /// <summary>
    /// 列出服务器提供的全部工具。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的调用。</param>
    /// <returns>工具描述符集合。</returns>
    /// <exception cref="McpException">服务端返回错误时抛出。</exception>
    public async Task<IReadOnlyList<McpToolDescriptor>> ListToolsAsync(CancellationToken ct = default)
    {
        var descriptors = await ExecuteAsync("列举工具", async client =>
        {
            // SDK 内部自动翻页，这里拿到的是全部工具。
            var tools = await client.ListToolsAsync(cancellationToken: ct).ConfigureAwait(false);
            var result = new List<McpToolDescriptor>(tools.Count);

            foreach (var tool in tools)
            {
                result.Add(new McpToolDescriptor(tool.Name, tool.Description, tool.JsonSchema.Clone()));
            }

            return result;
        }, ct).ConfigureAwait(false);

        return descriptors;
    }

    /// <summary>
    /// 调用服务器上的一个工具。
    /// </summary>
    /// <param name="toolName">服务器侧的工具名。</param>
    /// <param name="argumentsJson">参数 JSON 文本。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的调用。</param>
    /// <returns>工具返回的内容文本。</returns>
    /// <exception cref="McpException">服务端返回错误或结果被标记为失败时抛出。</exception>
    public async Task<string> CallToolAsync(string toolName, string argumentsJson, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toolName);

        var content = await ExecuteAsync($"调用工具 {toolName}", async client =>
        {
            var result = await client
                .CallToolAsync(toolName, ParseArguments(argumentsJson), cancellationToken: ct)
                .ConfigureAwait(false);

            var text = McpContentExtractor.Extract(result);

            if (result.IsError is true)
            {
                // 服务端把失败表达在结果里而不是异常里：转成异常，
                // 让执行器按"错误观测"回喂模型，而不是把失败当成正常输出。
                throw new McpException(
                    $"MCP 服务器 {_serverName} 的工具 {toolName} 返回失败：{text}",
                    _serverName);
            }

            return text;
        }, ct).ConfigureAwait(false);

        return content;
    }

    /// <summary>
    /// 在已连接的客户端上执行一次调用，并把 SDK 异常统一映射为 <see cref="McpException"/>。
    /// </summary>
    /// <typeparam name="T">调用结果类型。</typeparam>
    /// <param name="operation">操作名称，用于错误说明。</param>
    /// <param name="action">具体调用。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的连接建立。</param>
    /// <returns>调用结果。</returns>
    /// <remarks>
    /// 取消原样上抛：把用户中断说成"调用失败"会让调用方无法区分中断与故障。
    /// </remarks>
    /// <exception cref="McpException">服务端返回协议错误时抛出。</exception>
    private async Task<T> ExecuteAsync<T>(string operation, Func<SdkMcpClient, Task<T>> action, CancellationToken ct)
    {
        var client = await EnsureConnectedAsync(ct).ConfigureAwait(false);

        try
        {
            return await action(client).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (McpException)
        {
            throw;
        }
        catch (SdkMcpException ex)
        {
            throw new McpException($"MCP 服务器 {_serverName} {operation} 失败：{ex.Message}", ex, _serverName);
        }
    }

    /// <summary>
    /// 释放连接与底层资源。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        var client = _client;
        _client = null;

        if (client is not null)
        {
            try
            {
                await client.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // 释放失败不应影响进程退出：子进程与 HTTP 连接可能已被对方关闭。
                _logger.LogWarning(ex, "释放 MCP 服务器 {Server} 的客户端时失败。", _serverName);
            }
        }

        // 信号量故意不释放：并发调用 InitializeAsync 时可能仍有等待者，
        // 释放会让它们抛 ObjectDisposedException，而信号量本身没有需要释放的句柄。
    }

    /// <summary>
    /// 按服务器配置创建传输通道。
    /// </summary>
    private static IClientTransport CreateTransport(McpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new SdkMcpTransportFactory().Create(options);
    }

    /// <summary>
    /// 确保连接已建立，返回可用的 SDK 客户端。
    /// </summary>
    private async Task<SdkMcpClient> EnsureConnectedAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_client is not null)
        {
            return _client;
        }

        await InitializeAsync(ct).ConfigureAwait(false);
        return _client ?? throw new McpException($"MCP 服务器 {_serverName} 未能建立连接。", _serverName);
    }

    /// <summary>
    /// 把参数 JSON 文本转换为 SDK 需要的字典。
    /// </summary>
    /// <remarks>
    /// <para>参数值一律以 <see cref="JsonElement"/> 承载：这样 SDK 序列化回服务端时
    /// 保留原始数值精度与转义形式，避免 JSON→CLR 对象→JSON 的往返失真。</para>
    /// <para>参数不是合法 JSON 对象时传空字典，让服务端自己报参数错误——
    /// 服务端的错误信息比本地猜测更准确。</para>
    /// </remarks>
    internal static IReadOnlyDictionary<string, object?> ParseArguments(string argumentsJson)
    {
        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            return EmptyArguments();
        }

        try
        {
            using var document = JsonDocument.Parse(argumentsJson);

            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return EmptyArguments();
            }

            var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);

            foreach (var property in document.RootElement.EnumerateObject())
            {
                arguments[property.Name] = property.Value.Clone();
            }

            return arguments;
        }
        catch (JsonException)
        {
            return EmptyArguments();
        }
    }

    /// <summary>
    /// 构造空的参数集合。
    /// </summary>
    /// <remarks>
    /// 每次都返回新实例：SDK 可能持有并改写传入的字典，
    /// 共享同一个可变实例会把一次调用的参数泄漏到另一次调用。
    /// </remarks>
    private static IReadOnlyDictionary<string, object?> EmptyArguments() =>
        new Dictionary<string, object?>(StringComparer.Ordinal);
}
