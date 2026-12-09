namespace ReActAgent.HttpApi.Contracts;

/// <summary>
/// 表示服务的存活状态。
/// </summary>
public sealed record HealthResponse
{
    /// <summary>
    /// 获取状态标记；存活时为 <c>ok</c>。
    /// </summary>
    public string Status { get; init; } = "ok";
}
