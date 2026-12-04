namespace ReActAgent.Hosting;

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

/// <summary>
/// 表示一次对话的结果。
/// </summary>
public sealed record ChatResponseDto
{
    /// <summary>
    /// 获取最终答案。
    /// </summary>
    public required string Content { get; init; }

    /// <summary>
    /// 获取会话标识。
    /// </summary>
    public string? SessionId { get; init; }

    /// <summary>
    /// 获取完成的迭代轮数。
    /// </summary>
    public int Iterations { get; init; }

    /// <summary>
    /// 获取本次执行的 token 用量。
    /// </summary>
    public Abstractions.Models.TokenUsage? Usage { get; init; }

    /// <summary>
    /// 获取本次执行的估算费用（美元）。
    /// </summary>
    public decimal? EstimatedCost { get; init; }

    /// <summary>
    /// 获取执行状态。
    /// </summary>
    /// <remarks>
    /// 取值 <c>completed</c> 或 <c>suspended</c>：挂起时宿主应把
    /// <see cref="PendingQuestion"/> 转交给用户，再带回答重新调用。
    /// </remarks>
    public string State { get; init; } = "completed";

    /// <summary>
    /// 获取等待人工回答的问题。
    /// </summary>
    public string? PendingQuestion { get; init; }
}

/// <summary>
/// 表示流式响应中的一条 SSE 事件。
/// </summary>
/// <param name="Type">事件类型：<c>delta</c>、<c>event</c> 或 <c>done</c>。</param>
/// <param name="Data">事件数据（JSON 文本）。</param>
public sealed record SseEvent(string Type, string Data);
