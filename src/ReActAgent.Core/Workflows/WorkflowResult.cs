using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Workflows;

/// <summary>
/// 表示一次工作流执行的结果。
/// </summary>
public sealed record WorkflowResult
{
    /// <summary>
    /// 获取工作流的最终输出。
    /// </summary>
    /// <remarks>
    /// 顺序工作流取最后一个节点的输出；并行工作流取各节点输出的合并文本；
    /// 条件工作流取被执行节点的输出。
    /// </remarks>
    public required string Output { get; init; }

    /// <summary>
    /// 获取各节点的输出，按节点名称索引。
    /// </summary>
    public IReadOnlyDictionary<string, string> StepOutputs { get; init; } =
        new Dictionary<string, string>();

    /// <summary>
    /// 获取实际执行的节点名称，按执行顺序排列。
    /// </summary>
    public IReadOnlyList<string> ExecutedSteps { get; init; } = [];

    /// <summary>
    /// 获取各节点产生的轨迹步骤。
    /// </summary>
    /// <remarks>
    /// 工作流本身不产生轨迹事件；这里汇总各节点的轨迹，
    /// 由宿主决定如何输出。
    /// </remarks>
    public IReadOnlyList<AgentStep> Steps { get; init; } = [];
}
