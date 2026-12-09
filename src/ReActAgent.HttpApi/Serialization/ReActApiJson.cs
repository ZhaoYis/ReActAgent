using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReActAgent.HttpApi.Serialization;

/// <summary>
/// 定义 HTTP API 统一的 JSON 序列化约定。
/// </summary>
/// <remarks>
/// <para><b>为什么集中在一处：</b>同步响应由 MVC 序列化，SSE 的结束事件由
/// <c>SseEventFormatter</c> 序列化。两条路径描述的是同一份执行结果，
/// 若各自使用默认选项，同一份结果会出现两种字段形态。</para>
/// <para><b>约定：</b>camelCase 命名；null 值不写出；枚举按名称写出；非 ASCII 字符不转义。</para>
/// <para><b>线程安全：</b>本类型只提供纯函数，不持有可变状态。</para>
/// </remarks>
public static class ReActApiJson
{
    /// <summary>
    /// 创建一份 API 专用的序列化选项。
    /// </summary>
    /// <returns>新的序列化选项。</returns>
    public static JsonSerializerOptions CreateOptions() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// 把 API 的序列化约定应用到给定选项。
    /// </summary>
    /// <param name="options">目标选项；通常取自 MVC 的 <c>JsonOptions</c>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 已存在的枚举转换器不会被重复添加：MVC 的默认选项里可能已带同名转换器。
    /// </remarks>
    public static void Apply(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;

        if (!options.Converters.Any(converter => converter is JsonStringEnumConverter))
        {
            options.Converters.Add(new JsonStringEnumConverter());
        }
    }
}
