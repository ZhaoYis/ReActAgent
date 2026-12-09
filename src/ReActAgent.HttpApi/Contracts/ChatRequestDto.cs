namespace ReActAgent.HttpApi.Contracts;

/// <summary>
/// 表示一次对话请求。
/// </summary>
/// <remarks>
/// 请求体字段名采用 camelCase，与 ASP.NET Core 的默认 JSON 命名策略一致。
/// </remarks>
public sealed record ChatRequestDto
{
    /// <summary>
    /// 获取用户输入。
    /// </summary>
    public string? Input { get; init; }

    /// <summary>
    /// 获取会话标识。
    /// </summary>
    /// <remarks>
    /// 为空表示不启用会话记忆；给定则在该会话上继续。
    /// </remarks>
    public string? SessionId { get; init; }
}
