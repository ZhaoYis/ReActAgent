using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net.Http;
using System.Text;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// HTTP 请求工具的参数。
/// </summary>
public sealed record HttpRequestParameters
{
    /// <summary>
    /// 获取要请求的 URL。
    /// </summary>
    [Required]
    [Description("要请求的完整 URL，必须是 http 或 https 开头")]
    public string Url { get; init; } = string.Empty;

    /// <summary>
    /// 获取 HTTP 方法，默认 <c>GET</c>。
    /// </summary>
    [Description("HTTP 方法，例如 GET、POST、PUT、DELETE；默认 GET")]
    public string Method { get; init; } = "GET";

    /// <summary>
    /// 获取可选的请求体文本。
    /// </summary>
    [Description("可选的请求体文本，仅在 POST、PUT 等方法下使用")]
    public string? Body { get; init; }

    /// <summary>
    /// 获取可选的自定义请求头，格式为 JSON 对象字符串。
    /// </summary>
    [Description("可选的自定义请求头，JSON 对象格式，例如 {\"X-Token\":\"abc\"}")]
    public string? HeadersJson { get; init; }
}

/// <summary>
/// 发起 HTTP 请求以获取外部信息的工具。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>有。会对外部服务发起网络请求；
/// 默认只使用 GET 与 HEAD，避免对第三方产生不可逆的副作用。</para>
/// <para><b>权限与路径约束：</b>目标域名必须在白名单内，且协议只能是 http 或 https；
/// 响应体会被截断以控制上下文体积。</para>
/// <para><b>失败条件：</b>URL 非法、域名不在白名单、请求超时或网络异常时抛出
/// <see cref="ToolExecutionException"/>。</para>
/// </remarks>
[Tool(Description = "向白名单内的网址发起 HTTP 请求并返回响应内容。")]
public sealed class HttpTool : ToolBase<HttpRequestParameters>
{
    private static readonly HttpClient SharedClient = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
    })
    {
        // 单次请求的超时由本工具用取消令牌控制，避免与共享客户端的全局超时冲突。
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private static readonly HashSet<string> ReadOnlyMethods =
        new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD" };

    private readonly ToolOptions _options;
    private readonly HttpClient _client;

    /// <summary>
    /// 使用给定的工具配置初始化工具。
    /// </summary>
    /// <param name="options">工具配置，提供域名白名单、方法白名单与超时设置。</param>
    public HttpTool(ToolOptions options)
        : this(options, SharedClient)
    {
    }

    /// <summary>
    /// 使用给定的工具配置与 HTTP 客户端初始化工具。
    /// </summary>
    /// <param name="options">工具配置，提供域名白名单、方法白名单与超时设置。</param>
    /// <param name="client">发起请求的 HTTP 客户端；由调用方负责其生命周期。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public HttpTool(ToolOptions options, HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(client);

        _options = options;
        _client = client;
    }

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "http_request";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "向白名单内的网址发起 HTTP 请求并返回响应内容。目标域名必须在允许列表内，"
        + $"当前允许的请求方法：{string.Join("、", _options.AllowedMethods)}。";

    /// <summary>
    /// 发起 HTTP 请求。
    /// </summary>
    /// <param name="parameters">工具参数，包含 URL、方法、请求体与请求头。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>响应状态与响应体文本。</returns>
    /// <exception cref="ToolExecutionException">校验失败、超时或网络异常时抛出。</exception>
    protected override async Task<string> ExecuteAsync(HttpRequestParameters parameters, CancellationToken ct)
    {
        if (!Uri.TryCreate(parameters.Url?.Trim(), UriKind.Absolute, out var uri))
        {
            throw new ToolExecutionException($"URL 格式非法：'{parameters.Url}'。");
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ToolExecutionException($"只允许 http 与 https 协议，收到 '{uri.Scheme}'。");
        }

        if (!IsHostAllowed(uri.Host))
        {
            throw new ToolExecutionException(
                $"域名 '{uri.Host}' 不在允许访问的白名单内，请求已被拒绝。白名单：{_options.AllowedHosts.Count} 项。");
        }

        var method = string.IsNullOrWhiteSpace(parameters.Method) ? "GET" : parameters.Method.Trim().ToUpperInvariant();

        if (!IsMethodAllowed(method))
        {
            throw new ToolExecutionException(
                $"请求方法 '{method}' 不在允许列表内。允许的方法：{string.Join("、", _options.AllowedMethods)}。"
                + "写入类请求需要显式放开该限制。");
        }

        using var request = new HttpRequestMessage(new HttpMethod(method), uri);

        foreach (var (name, value) in ParseHeaders(parameters.HeadersJson))
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        // 请求体只对真正带语义的方法有意义；GET/HEAD 携带体会被多数服务端忽略甚至报错。
        if (!string.IsNullOrEmpty(parameters.Body) && !ReadOnlyMethods.Contains(method))
        {
            request.Content = new StringContent(parameters.Body, Encoding.UTF8, "text/plain");
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.HttpTimeoutSeconds)));

        try
        {
            using var response = await _client
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutSource.Token)
                .ConfigureAwait(false);

            var body = await response.Content.ReadAsStringAsync(timeoutSource.Token).ConfigureAwait(false);

            if (body.Length > _options.MaxHttpResponseChars)
            {
                body = string.Concat(
                    body.AsSpan(0, _options.MaxHttpResponseChars),
                    $"...[响应已截断，原始长度 {body.Length} 字符]");
            }

            return $"HTTP {(int)response.StatusCode} {response.StatusCode}{Environment.NewLine}{body}";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw new ToolExecutionException(
                $"请求超时（{_options.HttpTimeoutSeconds} 秒）：{uri}", null)
            { ToolName = Name };
        }
        catch (HttpRequestException ex)
        {
            throw new ToolExecutionException($"请求失败：{ex.Message}", ex) { ToolName = Name };
        }
    }

    /// <summary>
    /// 判断目标域名是否在白名单内。
    /// </summary>
    /// <param name="host">目标域名。</param>
    /// <returns>允许访问返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 支持两种匹配方式：精确域名，以及以 <c>*.</c> 开头的子域通配。
    /// 白名单为空时一律拒绝——网络访问必须显式开启。
    /// </remarks>
    private bool IsHostAllowed(string host)
    {
        foreach (var pattern in _options.AllowedHosts)
        {
            if (string.IsNullOrWhiteSpace(pattern))
            {
                continue;
            }

            var trimmed = pattern.Trim();

            if (trimmed.StartsWith("*.", StringComparison.Ordinal))
            {
                if (host.EndsWith(trimmed[1..], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            else if (string.Equals(host, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断请求方法是否在白名单内。
    /// </summary>
    /// <param name="method">请求方法（已转成大写）。</param>
    /// <returns>允许使用返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 白名单默认为只读方法；写入类方法必须由使用者显式放开。
    /// </remarks>
    private bool IsMethodAllowed(string method)
    {
        foreach (var allowed in _options.AllowedMethods)
        {
            if (string.IsNullOrWhiteSpace(allowed))
            {
                continue;
            }

            if (string.Equals(allowed.Trim(), method, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 解析自定义请求头。
    /// </summary>
    /// <param name="headersJson">JSON 对象文本。</param>
    /// <returns>请求头键值对。</returns>
    /// <exception cref="ToolExecutionException">请求头不是合法 JSON 对象时抛出。</exception>
    private static IEnumerable<KeyValuePair<string, string>> ParseHeaders(string? headersJson)
    {
        if (string.IsNullOrWhiteSpace(headersJson))
        {
            yield break;
        }

        System.Text.Json.JsonDocument document;
        try
        {
            document = System.Text.Json.JsonDocument.Parse(headersJson);
        }
        catch (System.Text.Json.JsonException ex)
        {
            throw new ToolExecutionException($"请求头不是合法的 JSON 对象：{ex.Message}", ex);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                throw new ToolExecutionException("请求头必须是 JSON 对象。");
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                yield return new KeyValuePair<string, string>(property.Name, property.Value.ToString());
            }
        }
    }
}
