namespace ReActAgent.Core.Execution;

/// <summary>
/// 配置工具执行的行为。
/// </summary>
public sealed class ToolExecutionOptions
{
    /// <summary>
    /// 获取或设置单次工具调用的超时时间。
    /// </summary>
    /// <remarks>
    /// 超时会被转换为失败观测回喂模型，而不是让整个流程中断。
    /// </remarks>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 获取或设置是否并行执行同一轮中的多个工具调用。
    /// </summary>
    public bool AllowParallel { get; set; } = true;

    /// <summary>
    /// 获取或设置单次工具输出回喂给模型的最大字符数，超出部分会被截断。
    /// </summary>
    /// <remarks>
    /// 截断后的内容既是回喂模型的观测，也是写入轨迹的记录。
    /// </remarks>
    public int MaxOutputChars { get; set; } = 4000;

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
