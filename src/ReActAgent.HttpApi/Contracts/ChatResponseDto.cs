using ReActAgent.Abstractions.Models;

namespace ReActAgent.HttpApi.Contracts;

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
    public TokenUsage? Usage { get; init; }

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

    /// <summary>
    /// 获取等待用户处理的结构化交互。
    /// </summary>
    public PendingInteraction? PendingInteraction { get; init; }
}
