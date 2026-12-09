namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示 Agent 轨迹中的一个步骤，用于可观测性与问题定位。
/// </summary>
public sealed record AgentStep
{
    /// <summary>
    /// 获取该步骤所处的迭代序号，从 0 开始递增。
    /// </summary>
    public required int Iteration { get; init; }

    /// <summary>
    /// 获取该步骤所处的阶段。
    /// </summary>
    public required AgentStepPhase Phase { get; init; }

    /// <summary>
    /// 获取产生该步骤的执行体名称（主代理、子代理名等）。
    /// </summary>
    /// <remarks>
    /// <para>多代理场景下，同一条流里既有主代理的步骤也有子代理的步骤，
    /// 没有这个字段就无法区分归属。</para>
    /// <para>未归属时为 <see langword="null"/>：主代理默认不命名，
    /// 这样既有轨迹文件的形态不变。</para>
    /// </remarks>
    public string? AgentName { get; init; }

    /// <summary>
    /// 获取该步骤的推理文本；模型未产出可见思考时为 <see langword="null"/>。
    /// </summary>
    public string? Thought { get; init; }

    /// <summary>
    /// 获取该步骤请求的工具调用集合。
    /// </summary>
    public IReadOnlyList<ToolCall> ToolCalls { get; init; } = [];

    /// <summary>
    /// 获取该步骤调用的工具名；非行动阶段为 <see langword="null"/>。
    /// </summary>
    public string? ToolName { get; init; }

    /// <summary>
    /// 获取该步骤传递的工具参数 JSON。
    /// </summary>
    public string? ArgumentsJson { get; init; }

    /// <summary>
    /// 获取该步骤回填给模型的观测文本。
    /// </summary>
    public string? Observation { get; init; }

    /// <summary>
    /// 获取该步骤的观测是否为错误观测。
    /// </summary>
    public bool IsError { get; init; }

    /// <summary>
    /// 获取该步骤的最终答案文本；仅收尾阶段有值。
    /// </summary>
    public string? FinalAnswer { get; init; }

    /// <summary>
    /// 获取该步骤的耗时。
    /// </summary>
    public TimeSpan Elapsed { get; init; }

    /// <summary>
    /// 获取该步骤的开始时刻（UTC）。
    /// </summary>
    /// <remarks>
    /// 墙钟时间仅用于人读与跨进程关联；耗时计算一律使用单调时钟，
    /// 避免系统时间调整导致负值或跳变。
    /// </remarks>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>
    /// 获取该步骤的结束时刻（UTC）；步骤尚未结束时为 <see langword="null"/>。
    /// </summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>
    /// 获取该步骤自身消耗的时长；未知时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 该值只统计本步骤自身的时间，不含等待模型或等待工具的部分。
    /// </remarks>
    public TimeSpan? Duration { get; init; }

    /// <summary>
    /// 获取模型产出的首字延迟；非流式调用或未记录时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 无法测得时必须留空而不是估算——伪造的耗时比缺失的耗时有害。
    /// </remarks>
    public TimeSpan? TimeToFirstToken { get; init; }

    /// <summary>
    /// 获取该步骤关联的模型调用 token 用量；与模型调用无关时为 <see langword="null"/>。
    /// </summary>
    public TokenUsage? Usage { get; init; }

    /// <summary>
    /// 获取该步骤对应的工具调用标识；非工具阶段为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 行动阶段与观测阶段携带同一个标识，二者据此配对，
    /// 不依赖并行执行时的回调顺序。
    /// </remarks>
    public string? ToolCallId { get; init; }

    /// <summary>
    /// 获取该步骤的失败身份（如 <c>tool_timeout</c>、<c>model_unauthorized</c>）；
    /// 未失败时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 失败身份是稳定的机器可读标识，供统计与告警使用；
    /// 面向用户的说明放在 <see cref="ErrorReason"/>。
    /// </remarks>
    public string? ErrorName { get; init; }

    /// <summary>
    /// 获取该步骤的失败说明；未失败时为 <see langword="null"/>。
    /// </summary>
    public string? ErrorReason { get; init; }

    /// <summary>
    /// 获取该步骤的输出是否被截断。
    /// </summary>
    /// <remarks>
    /// 截断后的内容不足以复现问题，因此必须同时记录 <see cref="OutputLength"/>。
    /// </remarks>
    public bool IsTruncated { get; init; }

    /// <summary>
    /// 获取该步骤输出截断前的原始字符数；未发生截断时为 <see langword="null"/>。
    /// </summary>
    public int? OutputLength { get; init; }

    /// <summary>
    /// 获取使循环终止的原因；该步骤不是终止点时为 <see langword="null"/>。
    /// </summary>
    public string? TerminationReason { get; init; }

    /// <summary>
    /// 获取该步骤的估算费用（美元）。
    /// </summary>
    /// <remarks>
    /// 只有最终答案步骤带有值：它是整次执行累计费用的落点。
    /// 该值是估算值，不能当作账单金额。
    /// </remarks>
    public decimal? EstimatedCost { get; init; }
}
