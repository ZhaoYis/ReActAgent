namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示用户对挂起交互提交的决定。
/// </summary>
public sealed record PendingInteractionDecision
{
    /// <summary>
    /// 获取被回答的交互标识。
    /// </summary>
    public required string InteractionId { get; init; }

    /// <summary>
    /// 获取用户提交的答案、选项值或授权结果。
    /// </summary>
    public required string Value { get; init; }
}
