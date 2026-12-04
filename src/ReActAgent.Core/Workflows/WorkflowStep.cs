using ReActAgent.Abstractions;

namespace ReActAgent.Core.Workflows;

/// <summary>
/// 工作流中的一个节点。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只描述"由哪个代理执行、输入怎么来"，
/// 不描述执行顺序——顺序由工作流类型决定。</para>
/// </remarks>
public sealed record WorkflowStep
{
    /// <summary>
    /// 获取节点名称，用于结果与轨迹中的标识。
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// 获取执行该节点的代理。
    /// </summary>
    public required IAgent Agent { get; init; }

    /// <summary>
    /// 获取输入映射：把工作流输入与上游输出转换为本节点的输入。
    /// </summary>
    /// <remarks>
    /// <para>参数依次是工作流原始输入与上游节点的输出；
    /// 上游不存在时为 <see langword="null"/>。</para>
    /// <para>为 <see langword="null"/> 时默认把上游输出直接作为输入，
    /// 首个节点则使用工作流原始输入。</para>
    /// </remarks>
    public Func<string, string?, string>? InputMapper { get; init; }

    /// <summary>
    /// 获取该节点是否应被执行的条件。
    /// </summary>
    /// <remarks>
    /// <para>参数是工作流原始输入；返回 <see langword="true"/> 表示该节点应执行。</para>
    /// <para>为 <see langword="null"/> 时无条件执行。</para>
    /// </remarks>
    public Func<string, bool>? Condition { get; init; }
}
