namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一次 Agent 执行的结果。
/// </summary>
public sealed record AgentResult
{
    /// <summary>
    /// 获取本次执行产出的最终答案。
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

    /// <summary>
    /// 获取本次执行的估算费用（美元）。
    /// </summary>
    /// <remarks>
    /// <para>该值基于 token 用量与单价表估算，不含阶梯价与缓存折扣，
    /// 只能用于量级判断，不是账单金额。</para>
    /// <para>模型未知或未配置单价时为 <see langword="null"/>：
    /// "未知"与"零成本"必须区分开。</para>
    /// </remarks>
    public decimal? EstimatedCost { get; init; }

    /// <summary>
    /// 获取本次执行的结果状态。
    /// </summary>
    /// <remarks>
    /// 默认是 <see cref="AgentRunState.Completed"/>；
    /// 等待人工输入时为 <see cref="AgentRunState.Suspended"/>，
    /// 此时 <see cref="PendingQuestion"/> 给出需要回答的问题。
    /// </remarks>
    public AgentRunState State { get; init; } = AgentRunState.Completed;

    /// <summary>
    /// 获取等待人工回答的问题。
    /// </summary>
    /// <remarks>
    /// 仅在 <see cref="State"/> 为 <see cref="AgentRunState.Suspended"/> 时有值。
    /// </remarks>
    public string? PendingQuestion { get; init; }

    /// <summary>
    /// 获取等待用户处理的结构化交互。
    /// </summary>
    /// <remarks>
    /// 仅在 <see cref="State"/> 为 <see cref="AgentRunState.Suspended"/> 时有值。
    /// </remarks>
    public PendingInteraction? PendingInteraction { get; init; }

    /// <summary>
    /// 获取本轮转交的目标代理名称。
    /// </summary>
    /// <remarks>
    /// <para>非空表示本轮不是"给出最终答案"，而是把控制权交给另一个代理：
    /// <see cref="Content"/> 此时是转交说明，而不是最终答案。</para>
    /// <para>宿主据此把下一轮输入路由给目标代理。</para>
    /// </remarks>
    public string? HandoffTarget { get; init; }
}
