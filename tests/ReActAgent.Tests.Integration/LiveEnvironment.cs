namespace ReActAgent.Tests.Integration;

/// <summary>
/// 集成测试所需的环境信息。
/// </summary>
/// <param name="BaseUrl">服务基础地址。</param>
/// <param name="ApiKey">访问凭据。</param>
/// <param name="Model">模型名。</param>
public sealed record LiveEnvironment(string BaseUrl, string ApiKey, string Model)
{
    /// <summary>
    /// 尝试从环境变量读取集成测试所需的配置。
    /// </summary>
    /// <param name="environment">读取成功时返回配置；缺少任一变量时返回 <see langword="null"/>。</param>
    /// <returns>配置对象或 <see langword="null"/>。</returns>
    /// <remarks>
    /// 集成测试依赖真实服务，因此必须允许在没有密钥的环境下安全跳过，
    /// 而不是让测试失败。
    /// </remarks>
    public static LiveEnvironment? TryCreate()
    {
        var baseUrl = Environment.GetEnvironmentVariable("OPENAI_BASE_URL");
        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var model = Environment.GetEnvironmentVariable("OPENAI_MODEL");

        if (string.IsNullOrWhiteSpace(baseUrl)
            || string.IsNullOrWhiteSpace(apiKey)
            || string.IsNullOrWhiteSpace(model))
        {
            return null;
        }

        return new LiveEnvironment(baseUrl.TrimEnd('/'), apiKey, model);
    }
}
