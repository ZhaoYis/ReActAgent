namespace ReActAgent.Core.Execution;

/// <summary>
/// 配置工具执行前的审批策略。
/// </summary>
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
    /// 获取或设置缺少交互式确认器时是否挂起会话，等待 HTTP 客户端决策。
    /// </summary>
    /// <remarks>
    /// 仅供支持恢复交互的宿主启用；其它宿主仍按缺少确认器时拒绝处理。
    /// </remarks>
    public bool SuspendForApproval { get; set; }

    /// <summary>
    /// 获取或设置单次人工确认的等待时长。
    /// </summary>
    /// <remarks>
    /// 超时按拒绝处理：等待确认的交互不能无限期挂起 Agent。
    /// </remarks>
    public TimeSpan ApprovalTimeout { get; set; } = TimeSpan.FromSeconds(60);
}
