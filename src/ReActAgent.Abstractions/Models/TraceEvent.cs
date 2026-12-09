using ReActAgent.Abstractions;
namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 标识轨迹事件的类型。
/// </summary>
/// <remarks>
/// <para>事件类型构成轨迹的封闭词表：落盘与投影都以它为准，
/// 未在词表内的事实不会出现在轨迹里。</para>
/// <para>词表一旦发布即视为对外契约：新增类型向后兼容，
/// 既有类型的语义不允许改变。</para>
/// </remarks>
public enum TraceEventType
{
    /// <summary>
    /// 未知事件类型，作为枚举的占位值。
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 一轮 ReAct 循环开始。
    /// </summary>
    TurnStart = 1,

    /// <summary>
    /// 一轮 ReAct 循环结束，携带终止原因。
    /// </summary>
    TurnEnd = 2,

    /// <summary>
    /// 一次模型调用开始。
    /// </summary>
    ModelCall = 3,

    /// <summary>
    /// 一次模型调用因可重试故障被重试。
    /// </summary>
    /// <remarks>
    /// 该事件的 <c>DurationMs</c> 表示**退避等待时长**，不是本次模型调用的耗时；
    /// 时间轴把它画成一段等待，与“下一次重试在多久之后发生”对应。
    /// </remarks>
    ModelRetry = 4,

    /// <summary>
    /// 模型请求了一个工具调用。
    /// </summary>
    ToolCall = 5,

    /// <summary>
    /// 工具调用返回了结果。
    /// </summary>
    ToolResult = 6,

    /// <summary>
    /// 模型产出了一段流式内容增量。
    /// </summary>
    /// <remarks>
    /// 预留类型：内容增量目前由 <see cref="ITraceSink.OnContentDelta"/> 单独上报，
    /// 不经过事件通道，因此实际轨迹里不会出现该类型的事件。
    /// </remarks>
    ContentDelta = 7,

    /// <summary>
    /// 发生了结构化错误。
    /// </summary>
    Error = 8,

    /// <summary>
    /// 会话历史被压缩为摘要。
    /// </summary>
    /// <remarks>
    /// 事件携带被压缩的消息条数与摘要正文，便于复核压缩是否丢失了关键事实。
    /// </remarks>
    SessionSummary = 9,
}

/// <summary>
/// 表示轨迹中的一条事件。
/// </summary>
/// <remarks>
/// <para><b>用途：</b>事件通道承载步骤无法表达的跨阶段事实——
/// 轮次边界、模型调用跨度、工具调用与结果的配对、重试尝试与结构化错误。</para>
/// <para><b>与步骤的关系：</b><see cref="ITraceSink.OnStep"/> 面向"人读的阶段视图"，
/// 本事件面向"机器读的链路视图"；两者可同时产出，不互相替代。</para>
/// <para><b>线程安全：</b>本类型是不可变记录，实例一旦创建即不可修改，可安全跨线程传递。</para>
/// </remarks>
public sealed record TraceEvent
{
    /// <summary>
    /// 获取事件类型。
    /// </summary>
    public required TraceEventType Type { get; init; }

    /// <summary>
    /// 获取事件发生时刻（UTC）。
    /// </summary>
    /// <remarks>
    /// 该时刻用于跨进程对齐；耗时一律使用单调时钟计算。
    /// </remarks>
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>
    /// 获取事件所属的迭代序号，从 0 开始；不属于任何迭代时为 <see langword="null"/>。
    /// </summary>
    public int? Iteration { get; init; }

    /// <summary>
    /// 获取第几次尝试，从 1 开始；与重试次数无关时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 该值用于区分"一次很慢的调用"与"重试了多次的调用"。
    /// </remarks>
    public int? Attempt { get; init; }

    /// <summary>
    /// 获取事件的主体名称：工具名、模型名或终止原因等。
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// 获取产生该记录的执行体名称（主代理、子代理名等）。
    /// </summary>
    /// <remarks>
    /// <para>多代理场景下，同一条流里既有主代理的记录也有子代理的记录，
    /// 没有这个字段就无法区分归属，工具调用与结果也会配错。</para>
    /// <para>未归属时为 <see langword="null"/>：主代理默认不命名，
    /// 这样既有轨迹文件的形态不变。</para>
    /// </remarks>
    public string? AgentName { get; init; }

    /// <summary>
    /// 获取工具调用标识；工具调用与工具结果事件用它配对。
    /// </summary>
    public string? ToolCallId { get; init; }

    /// <summary>
    /// 获取工具参数的原始 JSON 文本。
    /// </summary>
    public string? ArgumentsJson { get; init; }

    /// <summary>
    /// 获取工具返回的观测文本。
    /// </summary>
    public string? Observation { get; init; }

    /// <summary>
    /// 获取模型产出的思考文本。
    /// </summary>
    public string? Thought { get; init; }

    /// <summary>
    /// 获取模型的最终答案文本。
    /// </summary>
    public string? FinalAnswer { get; init; }

    /// <summary>
    /// 获取流式内容增量片段。
    /// </summary>
    public string? Delta { get; init; }

    /// <summary>
    /// 获取失败身份（如 <c>tool_timeout</c>、<c>model_unauthorized</c>）。
    /// </summary>
    public string? ErrorName { get; init; }

    /// <summary>
    /// 获取面向使用者的失败说明。
    /// </summary>
    public string? ErrorReason { get; init; }

    /// <summary>
    /// 获取该事件是否表示失败。
    /// </summary>
    public bool IsError { get; init; }

    /// <summary>
    /// 获取该事件覆盖的时长（毫秒）；未知时为 <see langword="null"/>。
    /// </summary>
    public double? DurationMs { get; init; }

    /// <summary>
    /// 获取首字延迟（毫秒）；无法测得时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 测不到就留空：伪造的指标比缺失的指标更有害。
    /// </remarks>
    public double? TimeToFirstTokenMs { get; init; }

    /// <summary>
    /// 获取该事件关联的 token 用量。
    /// </summary>
    public TokenUsage? Usage { get; init; }

    /// <summary>
    /// 获取输出是否被截断。
    /// </summary>
    public bool IsTruncated { get; init; }

    /// <summary>
    /// 获取输出截断前的原始字符数。
    /// </summary>
    public int? OutputLength { get; init; }

    /// <summary>
    /// 获取循环终止原因；仅终止事件有值。
    /// </summary>
    public string? TerminationReason { get; init; }

    /// <summary>
    /// 获取会话摘要正文；仅 <see cref="TraceEventType.SessionSummary"/> 事件有值。
    /// </summary>
    /// <remarks>
    /// 摘要与"观测"是两件事：观测指工具结果回填模型，摘要指会话历史被压缩后的产物，
    /// 因此单独成字段，避免下游把摘要误当成工具观测。
    /// </remarks>
    public string? Summary { get; init; }

    /// <summary>
    /// 获取本次事件的估算费用（美元）。
    /// </summary>
    /// <remarks>
    /// 仅在能够按模型单价换算时才有值；它是估算值，不是账单金额。
    /// </remarks>
    public decimal? EstimatedCost { get; init; }
}
