namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一次会话的持久化状态。
/// </summary>
public sealed record AgentSession
{
    /// <summary>
    /// 获取会话的唯一标识。
    /// </summary>
    public required string SessionId { get; init; }

    /// <summary>
    /// 获取会话内的消息历史，按时间顺序排列。
    /// </summary>
    public IReadOnlyList<ChatMessage> Messages { get; init; } = [];

    /// <summary>
    /// 获取会话创建时间。
    /// </summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// 获取已挂起工具调用的结构化交互。
    /// </summary>
    /// <remarks>
    /// 仅在会话处于 <see cref="AgentSessionState.Suspended"/> 时有值。
    /// </remarks>
    public PendingInteraction? PendingInteraction { get; init; }

    /// <summary>
    /// 获取会话最近一次更新时间。
    /// </summary>
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>
    /// 获取附加在会话上的自定义元数据。
    /// </summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } =
        new Dictionary<string, string>();

    /// <summary>
    /// 获取会话的运行状态。
    /// </summary>
    /// <remarks>
    /// 挂起状态下会话里存在尚未得到结果的工具调用，
    /// 直接发起新任务会产生非法的消息序列，必须先补上人工输入。
    /// </remarks>
    public AgentSessionState State { get; init; } = AgentSessionState.Active;

    /// <summary>
    /// 获取挂起时等待人工输入的工具调用。
    /// </summary>
    /// <remarks>
    /// 会话处于 <see cref="AgentSessionState.Suspended"/> 时有值，
    /// 其它状态为 <see langword="null"/>。
    /// </remarks>
    public ToolCall? PendingToolCall { get; init; }
}
