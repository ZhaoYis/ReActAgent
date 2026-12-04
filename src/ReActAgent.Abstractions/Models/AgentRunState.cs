namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一次 Agent 执行的结果状态。
/// </summary>
public enum AgentRunState
{
    /// <summary>
    /// 执行已结束并给出最终答案。
    /// </summary>
    Completed = 0,

    /// <summary>
    /// 执行已挂起，等待人工输入后继续。
    /// </summary>
    /// <remarks>
    /// 挂起时 <see cref="AgentResult.PendingQuestion"/> 给出需要回答的问题，
    /// 宿主把回答通过 <c>ResumeAsync</c> 传回即可续跑。
    /// </remarks>
    Suspended = 1,
}
