using ModelContextProtocol.Authentication;
using ModelContextProtocol.Client;

namespace ReActAgent.Mcp;

/// <summary>
/// 把 MCP 服务器配置映射为协议传输通道。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>本接口只负责"配置 → 传输通道"的映射，
/// 不负责连接与协议交互（那是 <see cref="McpClient"/> 的职责）。</para>
/// <para><b>扩展点：</b>新增传输方式只需实现本接口并在
/// <see cref="SdkMcpTransportFactory"/> 中登记，无需改动客户端与注册表。</para>
/// </remarks>
internal interface IMcpTransportFactory
{
    /// <summary>
    /// 按配置创建传输通道。
    /// </summary>
    /// <param name="options">服务器配置。</param>
    /// <returns>可用于建立连接的传输通道。</returns>
    /// <exception cref="McpException">配置缺失或传输方式不受支持时抛出。</exception>
    IClientTransport Create(McpServerOptions options);
}

/// <summary>
/// 基于官方 MCP SDK 的传输工厂。
/// </summary>
/// <remarks>
/// <para>stdio 走 <see cref="StdioClientTransport"/>，HTTP 走 <see cref="HttpClientTransport"/>：
/// 后者默认自动探测（优先 Streamable HTTP，服务端不支持时回退 SSE），
/// 并支持会话恢复、附加请求头与 OAuth。</para>
/// <para>子进程的 stderr 由 SDK 持续读取并保留最近若干行，
/// 不会出现"服务端写日志把管道写满导致进程卡死"的问题。</para>
/// </remarks>
internal sealed class SdkMcpTransportFactory : IMcpTransportFactory
{
    /// <summary>
    /// 创建传输通道。
    /// </summary>
    /// <param name="options">服务器配置。</param>
    /// <returns>可用于建立连接的传输通道。</returns>
    /// <exception cref="McpException">配置缺失或传输方式不受支持时抛出。</exception>
    public IClientTransport Create(McpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return options.Transport.ToLowerInvariant() switch
        {
            "stdio" => CreateStdio(options),
            "http" or "https" => CreateHttp(options, HttpTransportMode.AutoDetect),
            "sse" => CreateHttp(options, HttpTransportMode.Sse),
            "streamable-http" => CreateHttp(options, HttpTransportMode.StreamableHttp),
            _ => throw new McpException(
                $"MCP 服务器 {options.Name} 的传输方式 {options.Transport} 不受支持，"
                + "可选值：stdio、http、sse、streamable-http。",
                options.Name),
        };
    }

    private static IClientTransport CreateStdio(McpServerOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Command))
        {
            throw new McpException($"MCP 服务器 {options.Name} 使用 stdio 传输但未配置 Command。", options.Name);
        }

        var transportOptions = new StdioClientTransportOptions
        {
            Name = options.Name,
            Command = options.Command,
            Arguments = options.Arguments.ToArray(),
            WorkingDirectory = options.WorkingDirectory,
            EnvironmentVariables = options.Environment.ToDictionary(pair => pair.Key, pair => (string?)pair.Value),
            ShutdownTimeout = TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds)),
        };

        return new StdioClientTransport(transportOptions);
    }

    private static IClientTransport CreateHttp(McpServerOptions options, HttpTransportMode mode)
    {
        if (string.IsNullOrWhiteSpace(options.Url))
        {
            throw new McpException($"MCP 服务器 {options.Name} 使用 http 传输但未配置 Url。", options.Name);
        }

        if (!Uri.TryCreate(options.Url, UriKind.Absolute, out var endpoint))
        {
            throw new McpException($"MCP 服务器 {options.Name} 的 Url {options.Url} 不是合法的绝对地址。", options.Name);
        }

        var transportOptions = new HttpClientTransportOptions
        {
            Endpoint = endpoint,
            Name = options.Name,
            TransportMode = mode,
            ConnectionTimeout = TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds)),
        };

        if (options.Headers.Count > 0)
        {
            transportOptions.AdditionalHeaders = new Dictionary<string, string>(options.Headers, StringComparer.OrdinalIgnoreCase);
        }

        if (options.OAuth is not null)
        {
            transportOptions.OAuth = BuildOAuth(options);
        }

        return new HttpClientTransport(transportOptions);
    }

    /// <summary>
    /// 把 OAuth 配置映射为 SDK 的客户端参数。
    /// </summary>
    private static ClientOAuthOptions BuildOAuth(McpServerOptions options)
    {
        var oauth = options.OAuth!;

        if (string.IsNullOrWhiteSpace(oauth.RedirectUri))
        {
            throw new McpException(
                $"MCP 服务器 {options.Name} 配置了 OAuth 但未提供 RedirectUri，"
                + "授权码需要回传到该地址换取令牌。",
                options.Name);
        }

        if (!Uri.TryCreate(oauth.RedirectUri, UriKind.Absolute, out var redirectUri))
        {
            throw new McpException(
                $"MCP 服务器 {options.Name} 的 OAuth RedirectUri {oauth.RedirectUri} 不是合法的绝对地址。",
                options.Name);
        }

        var clientOptions = new ClientOAuthOptions
        {
            RedirectUri = redirectUri,
            ClientId = oauth.ClientId,
            ClientSecret = oauth.ClientSecret,
        };

        if (oauth.Scopes.Count > 0)
        {
            clientOptions.Scopes = oauth.Scopes.ToArray();
        }

        return clientOptions;
    }
}
