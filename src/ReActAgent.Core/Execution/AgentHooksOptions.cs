namespace ReActAgent.Core.Execution;

/// <summary>
/// 配置生命周期钩子的异常处理策略。
/// </summary>
public sealed class AgentHooksOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Hooks";

    /// <summary>
    /// 获取或设置钩子抛出异常时是否按"拒绝"处理。
    /// </summary>
    /// <remarks>
    /// 默认关闭（放行）：宿主代码的缺陷不应让 Agent 完全不可用。
    /// 需要严格拦截的场景（例如工具执行前必须经过审批）可显式打开。
    /// </remarks>
    public bool FailClosed { get; set; }
}
