using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReActAgent.HttpApi.Serialization;

/// <summary>
/// 定义 HTTP API 统一的 JSON 序列化约定。
/// </summary>
public static class ReActApiJson
{
    /// <summary>
    /// 创建一份 API 专用的序列化选项。
    /// </summary>
    /// <returns>新的序列化选项。</returns>
    public static JsonSerializerOptions CreateOptions()
    {
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new JsonStringEnumConverter() }
        };
    }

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
