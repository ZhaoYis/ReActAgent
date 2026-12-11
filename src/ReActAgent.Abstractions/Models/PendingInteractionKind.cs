namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 标识等待用户处理的交互类型。
/// </summary>
public enum PendingInteractionKind
{
    /// <summary>
    /// 等待用户提供自由文本回答。
    /// </summary>
    Question = 0,

    /// <summary>
    /// 等待用户从服务端提供的选项中选择。
    /// </summary>
    Choice = 1,

    /// <summary>
    /// 等待用户批准或拒绝一次工具调用。
    /// </summary>
    Approval = 2,
}
