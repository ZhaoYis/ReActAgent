namespace ReActAgent.OpenAI;

/// <summary>
/// 配置 OpenAI 兼容协议服务的向量化连接参数。
/// </summary>
/// <remarks>
/// <para>对应配置文件的 <c>Embedding</c> 段。</para>
/// <para>刻意与 <see cref="OpenAiOptions"/> 分开：聊天模型与嵌入模型的
/// 模型名、超时都不相同，共用一份配置会让后装配的一方覆盖先装配的一方。</para>
/// </remarks>
public sealed class OpenAiEmbeddingOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Embedding";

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
    /// 获取或设置嵌入模型标识，例如 <c>text-embedding-3-small</c>。
    /// </summary>
    public string Model { get; set; } = "text-embedding-3-small";

    /// <summary>
    /// 获取或设置单次请求的超时秒数。
    /// </summary>
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>
    /// 获取或设置组织标识；不需要多组织隔离时留空。
    /// </summary>
    public string? Organization { get; set; }

    /// <summary>
    /// 获取或设置需要附加到每个请求上的自定义请求头。
    /// </summary>
    public IDictionary<string, string> ExtraHeaders { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
