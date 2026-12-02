namespace ReActAgent.Core.Execution;

/// <summary>
/// 配置工具执行前的审批策略。
/// </summary>
/// <remarks>
/// <para><b>为什么独立于 <see cref="ToolExecutionOptions"/>：</b>
/// 执行期参数（超时、并行、输出截断）与审批策略（是否需要确认、确认等待时长）
/// 是两类关注点：前者由执行器消费，后者由审批守卫消费。
/// 放在同一份配置里会让两个类各持一半语义。</para>
/// <para>对应配置文件的 <c>Approval</c> 段。</para>
/// </remarks>
public sealed class ToolApprovalOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Approval";

    /// <summary>
    /// 获取或设置是否要求有副作用的工具在执行前获得人工确认。
    /// </summary>
    /// <remarks>
    /// <para>默认开启：有副作用的操作默认需要确认，
    /// 只有显式关闭才会直接执行。默认拒绝比默认放行更安全——
    /// 配置遗漏造成的后果应当是"多问一次"，而不是"悄悄执行"。</para>
    /// <para>只有风险等级高于只读的工具才会触发确认。</para>
    /// </remarks>
    public bool RequireApproval { get; set; } = true;

    /// <summary>
    /// 获取或设置单次人工确认的等待时长。
    /// </summary>
    /// <remarks>
    /// 超时按拒绝处理：等待确认的交互不能无限期挂起 Agent。
    /// </remarks>
    public TimeSpan ApprovalTimeout { get; set; } = TimeSpan.FromSeconds(60);
}
