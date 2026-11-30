using System.Text.Json;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Mcp;

/// <summary>
/// 把多个 MCP 服务器的工具汇聚为一个工具注册表。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>注册表在 <see cref="InitializeAsync"/> 之后才可用：
/// MCP 的工具清单需要在连接建立后才能获取，而 <see cref="IToolRegistry.Definitions"/>
/// 是同步属性。</para>
/// <para><b>降级：</b>单个服务器不可用时只记录告警并跳过该服务器，不影响其它服务器与主流程。</para>
/// <para><b>生命周期：</b>注册表持有各服务器的客户端，释放时必须调用
/// <see cref="DisposeAsync"/>，否则 stdio 子进程与 HTTP 连接会残留。</para>
/// </remarks>
public sealed class McpToolRegistry : IToolRegistry, IAsyncDisposable
{
    private readonly IReadOnlyList<McpServerEntry> _servers;
    private readonly ILogger _logger;
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private IReadOnlyList<ToolDefinition>? _cachedDefinitions;

    /// <summary>
    /// 使用给定的服务器列表初始化注册表。
    /// </summary>
    /// <param name="servers">服务器条目列表。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="servers"/> 为 <see langword="null"/> 时抛出。</exception>
    public McpToolRegistry(IEnumerable<McpServerEntry> servers, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(servers);

        _servers = servers.ToList();
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    }

    /// <summary>
    /// 获取已发现的工具数量。
    /// </summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _tools.Count;
            }
        }
    }

    /// <summary>
    /// 获取当前注册的全部工具定义。
    /// </summary>
    public IReadOnlyList<ToolDefinition> Definitions
    {
        get
        {
            lock (_gate)
            {
                return _cachedDefinitions ??= BuildDefinitions();
            }
        }
    }

    /// <summary>
    /// 连接全部服务器并发现其工具。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的发现。</param>
    /// <returns>表示异步发现操作的任务。</returns>
    /// <remarks>
    /// 单个服务器失败不会中断整体流程：失败会被记录为告警，
    /// 该服务器的工具被整体跳过，主流程仍可使用其余工具。
    /// </remarks>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        foreach (var server in _servers)
        {
            try
            {
                await server.Client.InitializeAsync(ct).ConfigureAwait(false);
                var descriptors = await server.Client.ListToolsAsync(ct).ConfigureAwait(false);

                lock (_gate)
                {
                    foreach (var descriptor in descriptors)
                    {
                        var tool = new McpTool(server.Client, descriptor);
                        _tools[tool.Name] = tool;
                    }

                    _cachedDefinitions = null;
                }

                _logger.LogInformation(
                    "MCP 服务器 {Server} 已连接，发现 {Count} 个工具。",
                    server.Client.ServerName,
                    descriptors.Count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(
                    ex,
                    "MCP 服务器 {Server} 不可用，已跳过该服务器（不影响主流程）。",
                    server.Client.ServerName);
            }
        }
    }

    /// <summary>
    /// 判断指定名称的工具是否已发现。
    /// </summary>
    /// <param name="name">待查找的工具名。</param>
    /// <returns>已发现返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public bool Contains(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        lock (_gate)
        {
            return _tools.ContainsKey(name);
        }
    }

    /// <summary>
    /// 按名称解析工具实例。
    /// </summary>
    /// <param name="name">待解析的工具名。</param>
    /// <returns>对应的工具实例。</returns>
    /// <exception cref="ToolNotFoundException">名称未发现时抛出。</exception>
    public ITool Resolve(string name)
    {
        lock (_gate)
        {
            if (_tools.TryGetValue(name, out var tool))
            {
                return tool;
            }
        }

        throw new ToolNotFoundException(name);
    }

    /// <summary>
    /// 释放全部服务器的客户端。
    /// </summary>
    /// <returns>表示异步释放操作的值任务。</returns>
    /// <remarks>
    /// 客户端持有传输通道，stdio 传输的子进程由传输层在释放时终止。
    /// 单个服务器释放失败不影响其它服务器。
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        foreach (var server in _servers)
        {
            try
            {
                await server.Client.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "释放 MCP 服务器 {Server} 的客户端时失败。", server.Client.ServerName);
            }
        }
    }

    private IReadOnlyList<ToolDefinition> BuildDefinitions()
    {
        var definitions = new List<ToolDefinition>(_tools.Count);

        foreach (var tool in _tools.Values.OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            definitions.Add(new ToolDefinition
            {
                Type = "function",
                Function = new ToolFunctionDefinition
                {
                    Name = tool.Name,
                    Description = tool.Description,
                    Parameters = tool.ParametersSchema.Clone(),
                },
            });
        }

        return definitions;
    }
}

/// <summary>
/// 描述一个已连接的 MCP 服务器。
/// </summary>
/// <param name="Client">该服务器的客户端。</param>
public sealed record McpServerEntry(McpClient Client);
