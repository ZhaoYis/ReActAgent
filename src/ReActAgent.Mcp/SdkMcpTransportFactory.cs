using ModelContextProtocol.Authentication;
using ModelContextProtocol.Client;

namespace ReActAgent.Mcp;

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

        return ParseMode(options) switch
        {
            McpTransportMode.Stdio => new StdioClientTransport(CreateStdioOptions(options)),
            McpTransportMode.Http => new HttpClientTransport(CreateHttpOptions(options, HttpTransportMode.AutoDetect)),
            McpTransportMode.Sse => new HttpClientTransport(CreateHttpOptions(options, HttpTransportMode.Sse)),
            McpTransportMode.StreamableHttp => new HttpClientTransport(CreateHttpOptions(options, HttpTransportMode.StreamableHttp)),
            _ => throw new McpException(
                $"MCP 服务器 {options.Name} 的传输方式 {options.Transport} 不受支持，"
                + "可选值：stdio、http、sse、streamable-http。",
                options.Name),
        };
    }

    /// <summary>
    /// 构造 stdio 传输的 SDK 选项。
    /// </summary>
    /// <param name="options">服务器配置。</param>
    /// <returns>SDK 传输选项。</returns>
    /// <exception cref="McpException">缺少可执行文件时抛出。</exception>
    internal static StdioClientTransportOptions CreateStdioOptions(McpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.Command))
        {
            throw new McpException($"MCP 服务器 {options.Name} 使用 stdio 传输但未配置 Command。", options.Name);
        }

        return new StdioClientTransportOptions
        {
            Name = options.Name,
            Command = options.Command,
            Arguments = options.Arguments.ToArray(),
            WorkingDirectory = options.WorkingDirectory,
            EnvironmentVariables = options.Environment.ToDictionary(pair => pair.Key, pair => (string?)pair.Value),
            ShutdownTimeout = TimeoutOf(options),
        };
    }

    /// <summary>
    /// 构造 HTTP 传输的 SDK 选项。
    /// </summary>
    /// <param name="options">服务器配置。</param>
    /// <param name="mode">传输模式：自动探测、SSE 或 Streamable HTTP。</param>
    /// <returns>SDK 传输选项。</returns>
    /// <exception cref="McpException">地址缺失、非法或协议不受支持时抛出。</exception>
    internal static HttpClientTransportOptions CreateHttpOptions(McpServerOptions options, HttpTransportMode mode)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.Url))
        {
            throw new McpException($"MCP 服务器 {options.Name} 使用 http 传输但未配置 Url。", options.Name);
        }

        if (!Uri.TryCreate(options.Url, UriKind.Absolute, out var endpoint))
        {
            throw new McpException($"MCP 服务器 {options.Name} 的 Url {options.Url} 不是合法的绝对地址。", options.Name);
        }

        // 只允许 http/https：SDK 内部只支持这两种协议，
        // 让别的协议在这里失败可以给出可读的错误，而不是让 SDK 抛裸异常。
        if (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new McpException(
                $"MCP 服务器 {options.Name} 的 Url {options.Url} 使用了不受支持的协议 {endpoint.Scheme}，只允许 http 与 https。",
                options.Name);
        }

        var transportOptions = new HttpClientTransportOptions
        {
            Endpoint = endpoint,
            Name = options.Name,
            TransportMode = mode,
            ConnectionTimeout = TimeoutOf(options),
            KnownSessionId = options.SessionId,
        };

        if (options.Headers.Count > 0)
        {
            transportOptions.AdditionalHeaders = new Dictionary<string, string>(options.Headers, StringComparer.OrdinalIgnoreCase);
        }

        if (options.OAuth is not null)
        {
            transportOptions.OAuth = BuildOAuth(options);
        }

        return transportOptions;
    }

    /// <summary>
    /// 解析配置中的传输方式。
    /// </summary>
    /// <param name="options">服务器配置。</param>
    /// <returns>传输方式；无法识别时返回 <see cref="McpTransportMode.Unknown"/>。</returns>
    internal static McpTransportMode ParseMode(McpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return options.Transport.ToLowerInvariant() switch
        {
            "stdio" => McpTransportMode.Stdio,
            "http" or "https" => McpTransportMode.Http,
            "sse" => McpTransportMode.Sse,
            "streamable-http" => McpTransportMode.StreamableHttp,
            _ => McpTransportMode.Unknown,
        };
    }

    /// <summary>
    /// 计算连接超时时间。
    /// </summary>
    private static TimeSpan TimeoutOf(McpServerOptions options) =>
        TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds));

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
            ClientSecret = ResolveClientSecret(options),
        };

        if (oauth.Scopes.Count > 0)
        {
            clientOptions.Scopes = oauth.Scopes.ToArray();
        }

        return clientOptions;
    }

    /// <summary>
    /// 解析 OAuth 客户端密钥。
    /// </summary>
    /// <remarks>
    /// 密钥优先从环境变量读取：配置文件会进入版本库或构建产物，
    /// 密钥不应该跟着走。直接写在配置里的值仅作为本地开发的兜底。
    /// </remarks>
    private static string? ResolveClientSecret(McpServerOptions options)
    {
        var oauth = options.OAuth!;

        if (!string.IsNullOrWhiteSpace(oauth.ClientSecretEnvironmentVariable))
        {
            var value = Environment.GetEnvironmentVariable(oauth.ClientSecretEnvironmentVariable);

            if (!string.IsNullOrEmpty(value))
            {
                return value;
            }
        }

        return string.IsNullOrWhiteSpace(oauth.ClientSecret) ? null : oauth.ClientSecret;
    }
}
