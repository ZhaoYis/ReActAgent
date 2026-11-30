namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 标识一条对话消息的发送方角色。
/// </summary>
public enum ChatRole
{
    /// <summary>
    /// 系统指令，用于设定 Agent 的行为边界与输出格式。
    /// </summary>
    System = 0,

    /// <summary>
    /// 用户输入。
    /// </summary>
    User = 1,

    /// <summary>
    /// 模型回复，可能同时携带工具调用请求。
    /// </summary>
    Assistant = 2,

    /// <summary>
    /// 工具执行结果，用于回填模型发起的工具调用。
    /// </summary>
    Tool = 3,
}
