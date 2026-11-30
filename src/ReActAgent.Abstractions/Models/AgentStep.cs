namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示 ReAct 轨迹中的一个步骤，用于可观测性与问题定位。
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
}
