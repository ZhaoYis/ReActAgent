namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示服务端提供的一个用户决策选项。
/// </summary>
public sealed record PendingInteractionOption
{
    /// <summary>
    /// 获取提交给服务端的选项值。
    /// </summary>
    public required string Value { get; init; }

    /// <summary>
    /// 获取展示给用户的选项文字。
    /// </summary>
    public required string Label { get; init; }
}
