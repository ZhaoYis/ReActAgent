using System.Globalization;
using System.Text.Json.Serialization;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.OpenTelemetry;

/// <summary>
/// OTLP 导出用的跨度模型。
/// </summary>
/// <remarks>
/// <para><b>为什么自己定义：</b>只覆盖本项目需要的 OTLP/HTTP + JSON 结构，
/// 不引入整套 OpenTelemetry SDK。字段名与协议一致，便于后端直接消费。</para>
/// <para><b>序列化：</b>属性名保持协议原样（camelCase），数值型时间戳用字符串承载，
/// 避免 JSON 数字精度丢失。</para>
/// </remarks>
public sealed record OtlpSpan
{
    /// <summary>
    /// 获取轨迹标识，32 位十六进制字符串。
    /// </summary>
    public required string TraceId { get; init; }

    /// <summary>
    /// 获取跨度标识，16 位十六进制字符串。
    /// </summary>
    public required string SpanId { get; init; }

    /// <summary>
    /// 获取父跨度标识；顶层跨度为 <see langword="null"/>。
    /// </summary>
    public string? ParentSpanId { get; init; }

    /// <summary>
    /// 获取跨度名称。
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// 获取开始时间（Unix 纳秒，字符串承载）。
    /// </summary>
    public required string StartTimeUnixNano { get; init; }

    /// <summary>
    /// 获取结束时间（Unix 纳秒，字符串承载）。
    /// </summary>
    public string? EndTimeUnixNano { get; init; }

    /// <summary>
    /// 获取属性集合。
    /// </summary>
    public IReadOnlyList<OtlpAttribute> Attributes { get; init; } = [];

    /// <summary>
    /// 获取跨度状态。
    /// </summary>
    public OtlpStatus Status { get; init; } = new();
}

/// <summary>
/// 跨度的属性。
/// </summary>
/// <param name="Key">属性名。</param>
/// <param name="Value">属性值。</param>
public sealed record OtlpAttribute(string Key, OtlpAttributeValue Value);

/// <summary>
/// 属性值：OTLP 用带类型标记的对象承载不同类型的值。
/// </summary>
public sealed record OtlpAttributeValue
{
    /// <summary>
    /// 获取字符串值。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StringValue { get; init; }

    /// <summary>
    /// 获取整数值。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? IntValue { get; init; }

    /// <summary>
    /// 获取布尔值。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? BoolValue { get; init; }
}

/// <summary>
/// 跨度的状态。
/// </summary>
public sealed record OtlpStatus
{
    /// <summary>
    /// 获取状态码：0 未设置、1 正常、2 错误。
    /// </summary>
    public int Code { get; init; }

    /// <summary>
    /// 获取状态说明。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; init; }
}

/// <summary>
/// 一次导出的请求体。
/// </summary>
/// <param name="ResourceSpans">按资源分组的数据。</param>
public sealed record OtlpExportRequest(IReadOnlyList<OtlpResourceSpans> ResourceSpans);

/// <summary>
/// 一个资源下的跨度集合。
/// </summary>
/// <param name="Resource">资源属性。</param>
/// <param name="ScopeSpans">按作用域分组的跨度。</param>
public sealed record OtlpResourceSpans(OtlpResource Resource, IReadOnlyList<OtlpScopeSpans> ScopeSpans);

/// <summary>
/// 资源属性。
/// </summary>
/// <param name="Attributes">属性集合。</param>
public sealed record OtlpResource(IReadOnlyList<OtlpAttribute> Attributes);

/// <summary>
/// 一个作用域下的跨度集合。
/// </summary>
/// <param name="Scope">作用域信息。</param>
/// <param name="Spans">跨度集合。</param>
public sealed record OtlpScopeSpans(OtlpScope Scope, IReadOnlyList<OtlpSpan> Spans);

/// <summary>
/// 作用域信息。
/// </summary>
/// <param name="Name">作用域名。</param>
/// <param name="Version">作用域版本。</param>
public sealed record OtlpScope(string Name, string Version);

/// <summary>
/// 把时间点格式化为 OTLP 要求的 Unix 纳秒字符串。
/// </summary>
public static class OtlpTimestamp
{
    /// <summary>
    /// 把时间点格式化为 Unix 纳秒字符串。
    /// </summary>
    /// <param name="timestamp">时间点。</param>
    /// <returns>纳秒计数字符串。</returns>
    public static string ToUnixNano(DateTimeOffset timestamp) =>
        timestamp.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) + "000000";
}
