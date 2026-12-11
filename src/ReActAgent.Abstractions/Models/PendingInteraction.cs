namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示需要用户完成的挂起交互。
/// </summary>
public sealed record PendingInteraction
{
    /// <summary>
    /// 获取本次交互的唯一标识，用于校验恢复请求。
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// 获取交互类型。
    /// </summary>
    public required PendingInteractionKind Kind { get; init; }

    /// <summary>
    /// 获取展示给用户的问题或授权说明。
    /// </summary>
    public required string Prompt { get; init; }

    /// <summary>
    /// 获取可选决策；自由文本问题与授权交互为空。
    /// </summary>
    public IReadOnlyList<PendingInteractionOption> Options { get; init; } = [];

    /// <summary>
    /// 获取授权交互关联的工具名称；其它交互为空。
    /// </summary>
    public string? ToolName { get; init; }

    /// <summary>
    /// 获取授权交互关联的原始工具参数；其它交互为空。
    /// </summary>
    public string? ArgumentsJson { get; init; }
}
