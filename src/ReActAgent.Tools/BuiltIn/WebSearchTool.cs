using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 搜索工具的参数。
/// </summary>
public sealed record WebSearchParameters
{
    /// <summary>
    /// 获取搜索关键词。
    /// </summary>
    [Required]
    [Description("要检索的关键词或问题")]
    public string Query { get; init; } = string.Empty;
}

/// <summary>
/// 检索外部资料的工具。
/// </summary>
/// <remarks>
/// <para><b>作用：</b>把模型无法凭空知道的事实交给外部检索。
/// 搜索服务的形态由配置决定（端点 + 可选凭据），
/// 解析器容忍常见的返回结构差异。</para>
/// <para><b>副作用：</b>有。发起外部网络请求，只读不写。</para>
/// <para><b>权限与路径约束：</b>目标端点必须命中 <see cref="ToolOptions.AllowedHosts"/> 白名单，
/// 协议只能是 http 或 https；白名单为空时本工具不注册。
/// <b>重定向的每一跳都会重新校验域名与协议</b>——自动跟随重定向会让白名单内的站点
/// 把请求引到白名单之外，而搜索凭据就挂在请求头上。</para>
/// <para><b>失败条件：</b>查询为空、端点未配置、域名不在白名单、重定向指向白名单之外的域名、
/// 超时或网络异常时抛出 <see cref="ToolExecutionException"/>，
/// 由执行器转换为错误观测回喂模型。</para>
/// </remarks>
[Tool]
public sealed class WebSearchTool : ToolBase<WebSearchParameters>, IToolRiskMetadata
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
        // 白名单内的站点就能把请求引到白名单之外，搜索凭据会随请求头一起过去。
        AllowAutoRedirect = false,
    };

    private static readonly HttpClient SharedClient = new(SharedHandler)
    {
        // 单次请求的超时由本工具用取消令牌控制，避免与共享客户端的全局超时冲突。
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private readonly ToolOptions _options;
    private readonly HttpClient _client;

    /// <summary>
    /// 使用给定的配置初始化工具。
    /// </summary>
    /// <param name="options">工具配置，提供搜索端点、白名单与超时设置。</param>
    public WebSearchTool(ToolOptions options)
        : this(options, SharedClient)
    {
    }

    /// <summary>
    /// 使用给定的配置与 HTTP 客户端初始化工具。
    /// </summary>
    /// <param name="options">工具配置，提供搜索端点、白名单与超时设置。</param>
    /// <param name="client">发起请求的 HTTP 客户端；由调用方负责其生命周期。
    /// 客户端必须关闭自动重定向，否则本工具的逐跳白名单校验会被绕过。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public WebSearchTool(ToolOptions options, HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(client);

        _options = options;
        _client = client;
    }

    /// <summary>
    /// 共享客户端是否会自动跟随重定向；仅供单元测试断言。
    /// </summary>
    /// <remarks>
    /// 该值必须为 <see langword="false"/>：
    /// 自动跟随会绕过本工具逐跳执行的域名白名单校验。
    /// </remarks>
    internal static bool SharedClientAutoRedirects => SharedHandler.AllowAutoRedirect;

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "web_search";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "检索外部资料并返回若干条标题、链接与摘要。适合查询事实、文档与最新信息；"
        + "返回内容来自外部来源，使用前请自行核实。";

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>检索只读取外部内容，恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    /// <remarks>
    /// 声明为只读是必要的：未声明风险等级的工具一律按有副作用处理，
    /// 会被拦在人工确认环节，而检索正是最常用的操作。
    /// </remarks>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.ReadOnly;

    /// <summary>
    /// 执行一次检索。
    /// </summary>
    /// <param name="parameters">工具参数，包含查询关键词。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>格式化后的结果文本。</returns>
    /// <exception cref="ToolExecutionException">校验失败、超时或网络异常时抛出。</exception>
    protected override async Task<string> ExecuteAsync(WebSearchParameters parameters, CancellationToken ct)
    {
        var query = parameters.Query?.Trim();

        if (string.IsNullOrEmpty(query))
        {
            throw new ToolExecutionException("搜索关键词不能为空。", null) { ToolName = Name };
        }

        if (string.IsNullOrWhiteSpace(_options.SearchEndpoint))
        {
            throw new ToolExecutionException("未配置搜索端点。", null) { ToolName = Name };
        }

        if (!Uri.TryCreate(_options.SearchEndpoint, UriKind.Absolute, out var endpoint))
        {
            throw new ToolExecutionException($"搜索端点地址非法：'{_options.SearchEndpoint}'。", null) { ToolName = Name };
        }

        if (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new ToolExecutionException($"搜索端点只支持 http 与 https，收到 '{endpoint.Scheme}'。", null)
            {
                ToolName = Name,
            };
        }

        if (!IsHostAllowed(endpoint.Host))
        {
            throw new ToolExecutionException(
                $"搜索端点域名 '{endpoint.Host}' 不在允许访问的白名单内，请求已被拒绝。",
                null)
            {
                ToolName = Name,
            };
        }

        var requestUrl = BuildRequestUrl(endpoint, query);

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.SearchTimeoutSeconds)));

        string body;

        try
        {
            using var response = await SendWithWhitelistedRedirectsAsync(requestUrl, timeoutSource.Token)
                .ConfigureAwait(false);

            response.EnsureSuccessStatusCode();

            body = await ReadBoundedAsync(response, _options.MaxHttpResponseChars, timeoutSource.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw new ToolExecutionException(
                $"搜索请求超时（{_options.SearchTimeoutSeconds} 秒）。",
                null)
            {
                ToolName = Name,
            };
        }
        catch (HttpRequestException ex)
        {
            throw new ToolExecutionException($"搜索请求失败：{ex.Message}", ex) { ToolName = Name };
        }

        IReadOnlyList<SearchResult> results;

        try
        {
            results = SearchResponseParser.Parse(body, Math.Max(1, _options.SearchMaxResults));
        }
        catch (System.Text.Json.JsonException ex)
        {
            throw new ToolExecutionException($"搜索结果无法解析：{ex.Message}", ex) { ToolName = Name };
        }

        if (results.Count == 0)
        {
            return $"没有找到与'{query}'相关的结果。";
        }

        return FormatResults(results);
    }

    /// <summary>
    /// 发起搜索请求，逐跳校验域名白名单。
    /// </summary>
    /// <param name="requestUrl">带查询参数的完整请求地址。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>最终响应；由调用方释放。</returns>
    /// <exception cref="ToolExecutionException">重定向目标不在白名单内或协议非法时抛出。</exception>
    /// <remarks>
    /// <para>重定向由本工具手动跟随：自动跟随不会重新校验域名，
    /// 白名单内的站点就能把请求引到白名单之外，而搜索凭据挂在请求头上。</para>
    /// <para>每一跳都在**发出请求之前**校验目标：越界的主机连一次请求都收不到，
    /// 凭据因此不会离开白名单。</para>
    /// </remarks>
    private async Task<HttpResponseMessage> SendWithWhitelistedRedirectsAsync(string requestUrl, CancellationToken ct)
    {
        var current = new Uri(requestUrl);

        for (var hop = 0; ; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);

            if (!string.IsNullOrWhiteSpace(_options.SearchApiKey))
            {
                request.Headers.TryAddWithoutValidation(
                    _options.SearchApiKeyHeader,
                    _options.SearchApiKeyPrefix + _options.SearchApiKey);
            }

            var response = await _client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);

            if (!IsRedirect(response.StatusCode) || hop >= MaxRedirects)
            {
                // 跳数用尽：把最后一个 3xx 响应原样交给上层处理。
                return response;
            }

            var target = ResolveRedirectTarget(current, response);

            if (target is null)
            {
                // 没有 Location 头的重定向无法跟随，按最终响应返回。
                return response;
            }

            // 先校验再发送：越界主机不得收到任何请求，凭据也就不会跟过去。
            EnsureTargetAllowed(target);

            response.Dispose();
            current = target;
        }
    }

    /// <summary>
    /// 校验重定向目标是否仍然在允许范围内。
    /// </summary>
    /// <param name="target">重定向目标地址。</param>
    /// <exception cref="ToolExecutionException">协议不是 http/https 或域名不在白名单内时抛出。</exception>
    private void EnsureTargetAllowed(Uri target)
    {
        if (target.Scheme != Uri.UriSchemeHttp && target.Scheme != Uri.UriSchemeHttps)
        {
            throw new ToolExecutionException(
                $"重定向目标只支持 http 与 https，收到 '{target.Scheme}'。",
                null)
            {
                ToolName = Name,
            };
        }

        if (!IsHostAllowed(target.Host))
        {
            throw new ToolExecutionException(
                $"重定向目标域名 '{target.Host}' 不在允许访问的白名单内，请求已被拒绝。",
                null)
            {
                ToolName = Name,
            };
        }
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
    /// 构造带查询词的请求地址。
    /// </summary>
    /// <param name="endpoint">搜索端点。</param>
    /// <param name="query">查询关键词。</param>
    /// <returns>请求地址。</returns>
    private static string BuildRequestUrl(Uri endpoint, string query)
    {
        var separator = string.IsNullOrEmpty(endpoint.Query) ? "?" : "&";

        return $"{endpoint}{separator}q={Uri.EscapeDataString(query)}&format=json";
    }

    /// <summary>
    /// 把结果格式化为面向模型的文本。
    /// </summary>
    /// <param name="results">结果集合。</param>
    /// <returns>格式化文本。</returns>
    private static string FormatResults(IReadOnlyList<SearchResult> results)
    {
        var builder = new StringBuilder();

        for (var i = 0; i < results.Count; i++)
        {
            var result = results[i];

            builder.Append(i + 1).Append(". ").AppendLine(result.Title);

            if (!string.IsNullOrEmpty(result.Url))
            {
                builder.Append("   链接: ").AppendLine(result.Url);
            }

            if (!string.IsNullOrEmpty(result.Snippet))
            {
                builder.Append("   摘要: ").AppendLine(result.Snippet);
            }
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// 判断域名是否在白名单内。
    /// </summary>
    /// <param name="host">目标域名。</param>
    /// <returns>在白名单内返回 <see langword="true"/>。</returns>
    private bool IsHostAllowed(string host) => HostAllowlist.IsAllowed(_options.AllowedHosts, host);

    /// <summary>
    /// 读取响应体并按上限截断。
    /// </summary>
    /// <param name="response">HTTP 响应。</param>
    /// <param name="maxChars">最大字符数。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>响应体文本。</returns>
    private static async Task<string> ReadBoundedAsync(
        HttpResponseMessage response,
        int maxChars,
        CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var buffer = new char[4096];
        var builder = new StringBuilder();
        int read;

        while ((read = await reader.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            builder.Append(buffer, 0, read);

            if (builder.Length >= maxChars)
            {
                break;
            }
        }

        return builder.Length > maxChars ? builder.ToString(0, maxChars) : builder.ToString();
    }
}
