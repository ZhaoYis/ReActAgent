namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 标识长时任务的状态。
/// </summary>
public enum JobStatus
{
    /// <summary>
    /// 任务正在执行。
    /// </summary>
    Running = 0,

    /// <summary>
    /// 任务已成功完成。
    /// </summary>
    Succeeded = 1,

    /// <summary>
    /// 任务执行失败。
    /// </summary>
    Failed = 2,
}

/// <summary>
/// 描述一个长时任务。
/// </summary>
public sealed record JobInfo
{
    /// <summary>
    /// 获取任务标识，用于后续轮次查询。
    /// </summary>
    /// <remarks>
    /// 登记时可以留空，由任务登记表生成。
    /// </remarks>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// 获取产生该任务的工具名。
    /// </summary>
    public string ToolName { get; init; } = string.Empty;

    /// <summary>
    /// 获取任务描述。
    /// </summary>
    /// <remarks>
    /// 用于让人看懂这个任务在做什么。
    /// </remarks>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// 获取任务状态。
    /// </summary>
    public JobStatus Status { get; init; } = JobStatus.Running;

    /// <summary>
    /// 获取任务的输出摘要。
    /// </summary>
    /// <remarks>
    /// 运行中时通常为空；完成后为执行结果，失败时为错误说明。
    /// </remarks>
    public string Output { get; init; } = string.Empty;

    /// <summary>
    /// 获取任务的开始时刻。
    /// </summary>
    public DateTimeOffset StartedAt { get; init; }

    /// <summary>
    /// 获取任务的完成时刻；未完成时为 <see langword="null"/>。
    /// </summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>
    /// 获取任务的耗时；未完成时为 <see langword="null"/>。
    /// </summary>
    public TimeSpan? Duration => CompletedAt is { } completed ? completed - StartedAt : null;
}
