using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 标识时间线片段的类别。
/// </summary>
public enum TrajectorySegmentKind
{
    /// <summary>
    /// 未知类别，作为枚举的占位值。
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 一次模型调用。
    /// </summary>
    Model = 1,

    /// <summary>
    /// 一次工具执行。
    /// </summary>
    Tool = 2,

    /// <summary>
    /// 一次重试等待。
    /// </summary>
    Retry = 3,

    /// <summary>
    /// 一个错误标记。
    /// </summary>
    Error = 4,
}

/// <summary>
/// 表示时间线上的一个可渲染片段。
/// </summary>
/// <remarks>
/// <para><b>用途：</b>把事件流投影成"一段时间内发生了什么"的视图，
/// 供控制台时间轴与后续的轨迹检查器消费。</para>
/// <para><b>缺失语义：</b>时长未知时 <see cref="Duration"/> 为 <see langword="null"/>，
/// 渲染方必须显示为"—"而不是补零。</para>
/// </remarks>
public sealed record TrajectorySegment
{
    /// <summary>
    /// 获取片段类别。
    /// </summary>
    public required TrajectorySegmentKind Kind { get; init; }

    /// <summary>
    /// 获取片段序号，从 1 开始，按开始时刻排列。
    /// </summary>
    public required int Index { get; init; }

    /// <summary>
    /// 获取片段开始时刻（UTC）。
    /// </summary>
    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>
    /// 获取片段结束时刻（UTC）；片段尚未结束时为 <see langword="null"/>。
    /// </summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>
    /// 获取片段自身耗时；未知时为 <see langword="null"/>。
    /// </summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>
    /// 获取首字延迟；不适用或未知时为 <see langword="null"/>。
    /// </summary>
    public TimeSpan? TimeToFirstToken { get; init; }

    /// <summary>
    /// 获取片段标题：工具名、模型名或错误身份。
    /// </summary>
    public string? Label { get; init; }

    /// <summary>
    /// 获取片段补充说明。
    /// </summary>
    public string? Detail { get; init; }

    /// <summary>
    /// 获取片段是否表示失败。
    /// </summary>
    public bool IsError { get; init; }

    /// <summary>
    /// 获取片段关联的 token 用量。
    /// </summary>
    public TokenUsage? Usage { get; init; }

    /// <summary>
    /// 获取片段所属的迭代序号。
    /// </summary>
    public int? Iteration { get; init; }

    /// <summary>
    /// 获取产生该片段的执行体名称；未归属时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 多代理场景下同一条流里混有各代理的片段，没有这个字段就无法分辨来源。
    /// </remarks>
    public string? AgentName { get; init; }
}
