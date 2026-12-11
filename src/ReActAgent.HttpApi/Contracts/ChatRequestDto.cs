namespace ReActAgent.HttpApi.Contracts;

/// <summary>
/// 表示一次对话请求。
/// </summary>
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
