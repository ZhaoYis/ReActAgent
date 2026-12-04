namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示会话的运行状态。
/// </summary>
public enum AgentSessionState
{
    /// <summary>
    /// 会话处于正常状态：可以接受新的任务输入。
    /// </summary>
    Active = 0,

    /// <summary>
    /// 会话处于挂起状态：正在等待人工输入，此前有工具调用尚未得到结果。
    /// </summary>
    /// <remarks>
    /// 挂起期间会话里存在"有调用请求但无对应结果"的工具调用，
    /// 因此不得直接发起新的任务：必须先补上人工输入。
    /// </remarks>
    Suspended = 1,
}
