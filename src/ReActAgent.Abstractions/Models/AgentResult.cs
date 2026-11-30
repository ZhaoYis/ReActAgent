namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一次 Agent 执行的结果。
/// </summary>
public sealed record AgentResult
{
    /// <summary>
    /// 获取 Agent 给出的最终答案文本。
    /// </summary>
    public required string Content { get; init; }

    /// <summary>
    /// 获取本次执行产生的完整轨迹。
    /// </summary>
    public IReadOnlyList<AgentStep> Steps { get; init; } = [];

    /// <summary>
    /// 获取本次执行累计消耗的 token 数量。
    /// </summary>
    public TokenUsage? Usage { get; init; }

    /// <summary>
    /// 获取本次执行实际发生的迭代轮数。
    /// </summary>
    public int Iterations { get; init; }

    /// <summary>
    /// 获取本次执行关联的会话标识；未启用会话记忆时为 <see langword="null"/>。
    /// </summary>
    public string? SessionId { get; init; }
}
