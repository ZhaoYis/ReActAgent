namespace ReActAgent.OpenAI;

/// <summary>
/// 配置 OpenAI 兼容协议服务的连接参数与默认采样参数。
/// </summary>
/// <remarks>
/// 对应配置文件的 <c>OpenAI</c> 段。所有 OpenAI 兼容服务（OpenAI 官方、DeepSeek、
/// Qwen、Kimi、Ollama、vLLM 等）均可通过调整 <see cref="BaseUrl"/> 与
/// <see cref="Model"/> 接入，代码无需改动。
/// </remarks>
public sealed class OpenAiOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "OpenAI";

    /// <summary>
    /// 获取或设置服务基础地址，需包含版本前缀，例如 <c>https://api.openai.com/v1</c>。
    /// </summary>
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";

    /// <summary>
    /// 获取或设置访问凭据。
    /// </summary>
    /// <remarks>
    /// 留空时由装配层从 <c>OPENAI_API_KEY</c> 环境变量注入；
    /// 该值不得写入日志、轨迹文件或异常信息。
    /// </remarks>
    public string? ApiKey { get; set; }

    /// <summary>
    /// 获取或设置默认模型标识，例如 <c>gpt-4o-mini</c>。
    /// </summary>
    public string Model { get; set; } = "gpt-4o-mini";

    /// <summary>
    /// 获取或设置单次请求的超时秒数。
    /// </summary>
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>
    /// 获取或设置组织标识；不需要多组织隔离时留空。
    /// </summary>
    public string? Organization { get; set; }

    /// <summary>
    /// 获取或设置默认采样温度。
    /// </summary>
    public double? Temperature { get; set; }

    /// <summary>
    /// 获取或设置默认的最大回复 token 数。
    /// </summary>
    public int? MaxTokens { get; set; }

    /// <summary>
    /// 获取或设置是否在流式响应的末尾附带 token 用量。
    /// </summary>
    /// <remarks>
    /// 依赖服务端的 <c>stream_options.include_usage</c> 扩展字段；
    /// 不支持该扩展的服务会忽略此参数，不影响主流程。
    /// </remarks>
    public bool IncludeUsageInStream { get; set; } = true;

    /// <summary>
    /// 获取或设置需要附加到每个请求上的自定义请求头。
    /// </summary>
    public IDictionary<string, string> ExtraHeaders { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 获取或设置备用模型列表，按顺序在主模型不可用时接管。
    /// </summary>
    /// <remarks>
    /// <para>只有限流（429）与服务端错误（5xx）会触发切换；
    /// 鉴权与参数错误不切换——换一家服务商也只会得到同样的错误。</para>
    /// <para>留空表示不启用故障转移，主模型失败即失败。</para>
    /// </remarks>
    public IList<OpenAiFallbackOptions> Fallbacks { get; } = [];
}

/// <summary>
/// 配置一个备用模型服务。
/// </summary>
/// <remarks>
/// 备用项只覆盖连接三要素（地址、凭据、模型名）；
/// 其余参数（超时、温度、请求头）沿用主配置。
/// </remarks>
public sealed class OpenAiFallbackOptions
{
    /// <summary>
    /// 获取或设置备用服务的基础地址，需包含版本前缀。
    /// </summary>
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";

    /// <summary>
    /// 获取或设置备用服务的访问凭据。
    /// </summary>
    /// <remarks>
    /// 留空时沿用主配置的凭据；该值不得写入日志、轨迹文件或异常信息。
    /// </remarks>
    public string? ApiKey { get; set; }

    /// <summary>
    /// 获取或设置备用服务的模型标识。
    /// </summary>
    public string Model { get; set; } = "gpt-4o-mini";
}
