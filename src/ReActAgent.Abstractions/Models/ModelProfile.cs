namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述一个模型的调用画像，用于按需创建对应的模型客户端。
/// </summary>
public sealed record ModelProfile
{
    /// <summary>
    /// 获取模型标识，例如 <c>gpt-4o-mini</c>。
    /// </summary>
    public required string Model { get; init; }

    /// <summary>
    /// 获取服务基础地址，需包含版本前缀（如 <c>https://host/v1</c>）；为空时使用提供方默认值。
    /// </summary>
    public string? BaseUrl { get; init; }

    /// <summary>
    /// 获取访问凭据；为空时由提供方从环境变量读取。
    /// </summary>
    /// <remarks>
    /// 该值不得写入日志、轨迹文件或异常信息。
    /// </remarks>
    public string? ApiKey { get; init; }

    /// <summary>
    /// 获取需要附加到每个请求上的自定义请求头。
    /// </summary>
    public IReadOnlyDictionary<string, string> ExtraHeaders { get; init; } =
        new Dictionary<string, string>();

    /// <summary>
    /// 获取默认采样温度。
    /// </summary>
    public double? Temperature { get; init; }

    /// <summary>
    /// 获取默认单次回复的最大 token 数。
    /// </summary>
    public int? MaxTokens { get; init; }
}
