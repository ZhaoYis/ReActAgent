using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.OpenTelemetry;

/// <summary>
/// 把轨迹事件按 OTLP/HTTP + JSON 协议导出到观测后端。
/// </summary>
public sealed class OtlpTraceSink : ITraceSinkContributor, IDisposable
{
    private readonly HttpClient _client;
    private readonly OtlpTraceOptions _options;
    private readonly OtlpEventMapper _mapper;
    private readonly ILogger<OtlpTraceSink> _logger;
    private readonly List<OtlpSpan> _buffer = [];
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _shutdown = new();

    /// <summary>
    /// 导出使用的 HTTP 客户端名称。
    /// </summary>
    /// <remarks>
    /// 客户端由 <c>IHttpClientFactory</c> 创建：连接复用与超时策略交给工厂统一管理。
    /// </remarks>
    public const string HttpClientName = "otlp";
    private readonly Task _worker;

    /// <summary>
    /// 使用给定的客户端工厂与配置初始化导出目标。
    /// </summary>
    /// <param name="httpClientFactory">HTTP 客户端工厂；用于创建具名客户端。</param>
    /// <param name="options">导出配置。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClientFactory"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public OtlpTraceSink(
        IHttpClientFactory httpClientFactory,
        IOptions<OtlpTraceOptions> options,
        ILogger<OtlpTraceSink>? logger = null)
        : this(
            (httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory)))
                .CreateClient(HttpClientName),
            (options ?? throw new ArgumentNullException(nameof(options))).Value,
            logger: logger)
    {
    }

    /// <summary>
    /// 使用给定的客户端与配置初始化导出目标。
    /// </summary>
    /// <param name="client">用于发送的 HTTP 客户端；由调用方负责其生命周期。</param>
    /// <param name="options">导出配置。</param>
    /// <param name="mapper">事件映射器；为 <see langword="null"/> 时新建一个。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public OtlpTraceSink(
        HttpClient client,
        OtlpTraceOptions options,
        OtlpEventMapper? mapper = null,
        ILogger<OtlpTraceSink>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);

        _client = client;
        _options = options;
        _mapper = mapper ?? new OtlpEventMapper();
        _logger = logger ?? NullLogger<OtlpTraceSink>.Instance;

        _worker = Task.Run(() => FlushLoopAsync(_shutdown.Token));
    }

    /// <summary>
    /// 获取该来源当前是否启用。
    /// </summary>
    /// <remarks>
    /// 恒为 <see langword="true"/>：导出目标由宿主显式注册，本身即表示启用。
    /// </remarks>
    public bool IsEnabled => true;

    /// <summary>
    /// 记录一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    /// <remarks>
    /// 步骤视图面向人读；事件通道已覆盖同样的信息，这里不重复导出。
    /// </remarks>
    public void OnStep(AgentStep step)
    {
        // 步骤视图面向人读；事件通道已覆盖同样的信息，这里不重复导出。
    }

    /// <summary>
    /// 记录一段内容增量。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    /// <remarks>
    /// 内容增量不导出：粒度太细，会淹没观测数据。
    /// </remarks>
    public void OnContentDelta(string delta)
    {
        // 内容增量不导出。
    }

    /// <summary>
    /// 映射轨迹事件为跨度并入队。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    public void OnEvent(TraceEvent traceEvent)
    {
        var span = _mapper.Map(traceEvent);

        lock (_gate)
        {
            _buffer.Add(span);

            if (_buffer.Count < Math.Max(1, _options.BatchSize))
            {
                return;
            }
        }

        _ = FlushAsync();
    }

    /// <summary>
    /// 立即发送已缓冲的跨度。
    /// </summary>
    /// <returns>表示异步操作的任务。</returns>
    public async Task FlushAsync()
    {
        List<OtlpSpan> batch;

        lock (_gate)
        {
            if (_buffer.Count == 0)
            {
                return;
            }

            batch = [.. _buffer];
            _buffer.Clear();
        }

        await SendAsync(batch).ConfigureAwait(false);
    }

    /// <summary>
    /// 停止后台刷新并把最后一批跨度发出去。
    /// </summary>
    /// <remarks>
    /// 该方法是幂等的：重复调用不会重复发送已发出的批次。
    /// </remarks>
    public void Dispose()
    {
        _shutdown.Cancel();

        try
        {
            _worker.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // 后台任务被取消属于正常收尾。
        }

        _shutdown.Dispose();
    }

    /// <summary>
    /// 后台定时刷新。
    /// </summary>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步操作的任务。</returns>
    private async Task FlushLoopAsync(CancellationToken ct)
    {
        var interval = TimeSpan.FromMilliseconds(Math.Max(100, _options.FlushIntervalMs));

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            await FlushAsync().ConfigureAwait(false);
        }

        // 关闭前把最后一批发出去。
        await FlushAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 发送一批跨度。
    /// </summary>
    /// <param name="batch">待发送的跨度集合。</param>
    /// <returns>表示异步操作的任务。</returns>
    private async Task SendAsync(IReadOnlyList<OtlpSpan> batch)
    {
        var request = new OtlpExportRequest(
        [
            new OtlpResourceSpans(
                new OtlpResource(
                [
                    new OtlpAttribute(
                        "service.name",
                        new OtlpAttributeValue { StringValue = _options.ServiceName }),
                ]),
                [
                    new OtlpScopeSpans(
                        new OtlpScope("ReActAgent", "0.1.0"),
                        batch),
                ]),
        ]);

        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, _options.Endpoint)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(request, SerializerOptions),
                    System.Text.Encoding.UTF8,
                    "application/json"),
            };

            foreach (var (name, value) in _options.Headers)
            {
                httpRequest.Headers.TryAddWithoutValidation(name, value);
            }

            httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds)));

            using var response = await _client
                .SendAsync(httpRequest, cts.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("OTLP 导出失败：HTTP {StatusCode}。", (int)response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            // 导出失败不影响主流程。
            _logger.LogWarning(ex, "OTLP 导出失败。");
        }
    }

    /// <summary>
    /// 序列化选项。
    /// </summary>
    /// <remarks>
    /// OTLP 的 JSON 字段名是 lowerCamelCase。
    /// </remarks>
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
