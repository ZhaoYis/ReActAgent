using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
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
/// <b>重定向的每一跳都会重新校验域名、协议与方法白名单</b>——
/// 自动跟随重定向会让白名单内的站点把请求引到白名单之外，等于绕过白名单；
/// 响应体会被截断以控制上下文体积。</para>
/// <para><b>失败条件：</b>URL 非法、域名不在白名单、重定向指向白名单之外的域名、
/// 请求超时或网络异常时抛出 <see cref="ToolExecutionException"/>。</para>
/// </remarks>
[Tool]
public sealed class HttpTool : ToolBase<HttpRequestParameters>, IToolRiskMetadata
{
    /// <summary>
    /// 最多跟随的重定向跳数。
    /// </summary>
    /// <remarks>
    /// 上限用于防御重定向环；超过上限时把最后一个 3xx 响应原样返回给模型。
    /// </remarks>
    private const int MaxRedirects = 5;

    private static readonly SocketsHttpHandler SharedHandler = new()
    {
        // 重定向必须由本工具手动跟随：自动跟随不会重新校验域名白名单，
        // 白名单内的站点就能把请求引到白名单之外，让白名单形同虚设。
        AllowAutoRedirect = false,
    };

    private static readonly HttpClient SharedClient = new(SharedHandler)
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
    /// <param name="client">发起请求的 HTTP 客户端；由调用方负责其生命周期。
    /// 客户端必须关闭自动重定向，否则本工具的逐跳白名单校验会被绕过。</param>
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
    /// 共享客户端是否会动跟随重定向；仅供单元测试断言。
    /// </summary>
    /// <remarks>
    /// 该值必须为 <see langword="false"/>：
    /// 自动跟随会绕过本工具逐跳执行的域名白名单校验。
    /// </remarks>
    internal static bool SharedClientAutoRedirects => SharedHandler.AllowAutoRedirect;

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
    /// <exception cref="ToolExecutionException">校验失败、重定向越权、超时或网络异常时抛出。</exception>
    protected override async Task<string> ExecuteAsync(HttpRequestParameters parameters, CancellationToken ct)
    {
        if (!Uri.TryCreate(parameters.Url?.Trim(), UriKind.Absolute, out var uri))
        {
            throw new ToolExecutionException($"URL 格式非法：'{parameters.Url}'。");
        }

        var method = string.IsNullOrWhiteSpace(parameters.Method) ? "GET" : parameters.Method.Trim().ToUpperInvariant();
        var headers = ParseHeaders(parameters.HeadersJson).ToArray();

        EnsureAllowed(uri, method);

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.HttpTimeoutSeconds)));

        try
        {
            var currentUri = uri;
            var currentMethod = method;
            string? currentBody = parameters.Body;

            for (var hop = 0; ; hop++)
            {
                using var request = BuildRequest(currentUri, currentMethod, headers, currentBody);

                // 用 ResponseHeadersRead 而不是 ResponseContentRead：
                // 后者会把整个响应体缓冲进内存，超大响应会直接撑爆进程。
                using var response = await _client
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token)
                    .ConfigureAwait(false);

                if (IsRedirect(response.StatusCode) && hop < MaxRedirects)
                {
                    var target = ResolveRedirectTarget(currentUri, response);

                    if (target is null)
                    {
                        // 没有 Location 头的重定向无法跟随，按最终响应返回。
                        return await FormatResponseAsync(response, timeoutSource.Token).ConfigureAwait(false);
                    }

                    var nextMethod = NextMethodAfterRedirect(response.StatusCode, currentMethod);
                    var nextBody = nextMethod == currentMethod ? currentBody : null;

                    // 每一跳都重新过白名单：自动跟随会让白名单内站点把请求引到白名单之外。
                    EnsureAllowed(target, nextMethod);

                    currentUri = target;
                    currentMethod = nextMethod;
                    currentBody = nextBody;
                    continue;
                }

                return await FormatResponseAsync(response, timeoutSource.Token).ConfigureAwait(false);
            }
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
    /// 校验目标地址与方法是否在允许范围内。
    /// </summary>
    /// <param name="uri">目标地址。</param>
    /// <param name="method">请求方法（已转成大写）。</param>
    /// <exception cref="ToolExecutionException">协议、域名或方法不在允许范围内时抛出。</exception>
    private void EnsureAllowed(Uri uri, string method)
    {
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ToolExecutionException($"只允许 http 与 https 协议，收到 '{uri.Scheme}'。");
        }

        if (!IsHostAllowed(uri.Host))
        {
            throw new ToolExecutionException(
                $"域名 '{uri.Host}' 不在允许访问的白名单内，请求已被拒绝。白名单：{_options.AllowedHosts.Count} 项。");
        }

        if (!IsMethodAllowed(method))
        {
            throw new ToolExecutionException(
                $"请求方法 '{method}' 不在允许列表内。允许的方法：{string.Join("、", _options.AllowedMethods)}。"
                + "写入类请求需要显式放开该限制。");
        }
    }

    /// <summary>
    /// 构造一次请求。
    /// </summary>
    /// <param name="uri">目标地址。</param>
    /// <param name="method">请求方法（已转成大写）。</param>
    /// <param name="headers">自定义请求头。</param>
    /// <param name="body">请求体文本。</param>
    /// <returns>可发送的请求对象。</returns>
    private static HttpRequestMessage BuildRequest(
        Uri uri,
        string method,
        KeyValuePair<string, string>[] headers,
        string? body)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), uri);

        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        // 请求体只对真正带语义的方法有意义；GET/HEAD 携带体会被多数服务端忽略甚至报错。
        if (!string.IsNullOrEmpty(body) && !ReadOnlyMethods.Contains(method))
        {
            request.Content = new StringContent(body, Encoding.UTF8, "text/plain");
        }

        return request;
    }

    /// <summary>
    /// 判断状态码是否为重定向。
    /// </summary>
    /// <param name="status">响应状态码。</param>
    /// <returns>是重定向返回 <see langword="true"/>。</returns>
    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    /// <summary>
    /// 解析重定向目标地址。
    /// </summary>
    /// <param name="current">当前地址。</param>
    /// <param name="response">重定向响应。</param>
    /// <returns>重定向目标；响应没有 <c>Location</c> 头时返回 <see langword="null"/>。</returns>
    private static Uri? ResolveRedirectTarget(Uri current, HttpResponseMessage response)
    {
        var location = response.Headers.Location;

        if (location is null)
        {
            return null;
        }

        return location.IsAbsoluteUri ? location : new Uri(current, location);
    }

    /// <summary>
    /// 计算重定向之后应使用的请求方法。
    /// </summary>
    /// <param name="status">重定向响应状态码。</param>
    /// <param name="method">原请求方法。</param>
    /// <returns>重定向后使用的请求方法。</returns>
    /// <remarks>
    /// 303 见其它按协议规定改用 GET；301/302 沿用客户端历史行为，把 POST 改成 GET，
    /// 避免向可能不同的端点重复提交请求体；307/308 按协议保留原方法与请求体。
    /// </remarks>
    private static string NextMethodAfterRedirect(HttpStatusCode status, string method) => status switch
    {
        HttpStatusCode.SeeOther => "GET",
        HttpStatusCode.MovedPermanently or HttpStatusCode.Found when method == "POST" => "GET",
        _ => method,
    };

    /// <summary>
    /// 把响应整理成面向模型的文本。
    /// </summary>
    /// <param name="response">响应对象。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>状态行与响应体文本。</returns>
    private async Task<string> FormatResponseAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await ReadBodyAsync(response, ct).ConfigureAwait(false);
        return $"HTTP {(int)response.StatusCode} {response.StatusCode}{Environment.NewLine}{body}";
    }

    /// <summary>
    /// 读取响应体，超长时截断。
    /// </summary>
    /// <param name="response">响应对象。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>响应体文本；超长时只保留上限内的部分并标注截断。</returns>
    /// <remarks>
    /// 只读到上限再多一个字符：既能判断是否超限，又不会把超大响应整个读进内存。
    /// </remarks>
    private async Task<string> ReadBodyAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var limit = Math.Max(0, _options.MaxHttpResponseChars);

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var buffer = new char[limit + 1];
        var total = 0;

        while (total < buffer.Length)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        if (total <= limit)
        {
            return new string(buffer, 0, total);
        }

        // 服务端声明了长度时一并给出，便于判断被裁掉了多少。
        var suffix = response.Content.Headers.ContentLength is { } length
            ? $"...[响应已截断，原始长度 {length} 字节，上限 {limit} 字符]"
            : $"...[响应已截断，上限 {limit} 字符]";

        return string.Concat(new string(buffer, 0, limit), suffix);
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
    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>只读方法为 <see cref="ToolRisk.ReadOnly"/>，其余方法为 <see cref="ToolRisk.Mutating"/>。</returns>
    /// <remarks>
    /// <para>风险随参数变化：同一个工具的 GET 是只读的，POST 会改变外部状态。</para>
    /// <para>方法缺省时按只读处理：执行侧把缺省的 <c>method</c> 解析为 <c>GET</c>，
    /// 风险判定必须与实际执行保持一致，否则纯只读请求会平白多一次人工确认。</para>
    /// <para>参数不是合法 JSON、或 <c>method</c> 不是字符串时按
    /// <see cref="ToolRisk.Mutating"/> 处理——此时执行本身也会失败，
    /// 按更保守的等级处理即可。</para>
    /// </remarks>
    public ToolRisk GetRisk(ToolCall call)
    {
        try
        {
            using var document = JsonDocument.Parse(
                string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);

            if (!document.RootElement.TryGetProperty("method", out var method))
            {
                // 方法缺省：执行侧落到 GET，属于只读。
                return ToolRisk.ReadOnly;
            }

            if (method.ValueKind == JsonValueKind.Null)
            {
                // null 方法同样落到执行侧的缺省 GET。
                return ToolRisk.ReadOnly;
            }

            if (method.ValueKind != JsonValueKind.String)
            {
                // 非字符串方法在反序列化时会失败，执行不可能成功。
                return ToolRisk.Mutating;
            }

            var value = method.GetString();

            if (string.IsNullOrWhiteSpace(value))
            {
                // 空白方法落到执行侧的缺省 GET。
                return ToolRisk.ReadOnly;
            }

            if (string.Equals(value, "GET", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "HEAD", StringComparison.OrdinalIgnoreCase))
            {
                return ToolRisk.ReadOnly;
            }
        }
        catch (JsonException)
        {
            // 参数不是合法 JSON：后续执行会报错，这里按更保守的等级处理。
        }

        return ToolRisk.Mutating;
    }

}
