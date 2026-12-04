namespace ReActAgent.OpenTelemetry;

/// <summary>
/// 配置 OTLP 导出目标。
/// </summary>
/// <remarks>
/// 对应配置文件的 <c>OpenTelemetry</c> 段。默认关闭：
/// 导出是外部依赖，不应因为装了库就自动把轨迹发出去。
/// </remarks>
public sealed class OtlpTraceOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "OpenTelemetry";

    /// <summary>
    /// 获取或设置是否启用导出。
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// 获取或设置 OTLP 接收端地址。
    /// </summary>
    /// <remarks>
    /// 默认指向本地 OTLP HTTP 端口（4318）的 traces 路径。
    /// </remarks>
    public string Endpoint { get; set; } = "http://127.0.0.1:4318/v1/traces";

    /// <summary>
    /// 获取或设置需要附加到每个请求上的请求头。
    /// </summary>
    /// <remarks>
    /// 例如 <c>Authorization=Bearer ...</c>。取值不得写入日志或轨迹。
    /// </remarks>
    public IDictionary<string, string> Headers { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 获取或设置单次请求的超时秒数。
    /// </summary>
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// 获取或设置攒够多少个跨度后发送一次。
    /// </summary>
    /// <remarks>
    /// 批量发送能显著降低导出开销；代价是崩溃时最后一批会丢失。
    /// </remarks>
    public int BatchSize { get; set; } = 64;

    /// <summary>
    /// 获取或设置最长攒批时长（毫秒）。
    /// </summary>
    /// <remarks>
    /// 超过该时长即使没攒满也会发送，避免低频任务迟迟不落数据。
    /// </remarks>
    public int FlushIntervalMs { get; set; } = 5000;

    /// <summary>
    /// 获取或设置服务名，写入资源的 <c>service.name</c> 属性。
    /// </summary>
    public string ServiceName { get; set; } = "react-agent";
}
