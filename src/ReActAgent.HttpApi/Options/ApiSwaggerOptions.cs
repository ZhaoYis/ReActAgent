namespace ReActAgent.HttpApi.Options;

/// <summary>
/// 配置 HTTP API 的 Swagger 文档与 UI。
/// </summary>
/// <remarks>
/// 配置节为 <c>Swagger</c>；启用开关为 <c>Swagger:Enabled</c>。
/// </remarks>
public sealed class ApiSwaggerOptions
{
    /// <summary>
    /// 配置节名称。
    /// </summary>
    public const string SectionName = "Swagger";

    /// <summary>
    /// 获取或设置是否启用 Swagger 文档与 UI。
    /// </summary>
    /// <remarks>
    /// 默认关闭：文档会暴露接口结构，生产环境需显式开启。
    /// </remarks>
    public bool Enabled { get; set; }

    /// <summary>
    /// 获取或设置文档标题。
    /// </summary>
    public string DocumentTitle { get; set; } = "ReActAgent HTTP API";

    /// <summary>
    /// 获取或设置文档描述。
    /// </summary>
    public string DocumentDescription { get; set; } = "把 Agent 暴露为 HTTP + SSE 接口。";

    /// <summary>
    /// 获取或设置文档中的接口版本号。
    /// </summary>
    public string DocumentVersion { get; set; } = "v1";
}
