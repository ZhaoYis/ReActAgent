namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一次会话的持久化状态。
/// </summary>
/// <remarks>
/// 该类型为不可变值对象：追加消息需以 <c>with</c> 表达式生成新实例，
/// 由 <c>ISessionStore</c> 负责原子替换存储中的版本。
/// </remarks>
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
    /// 获取会话最近一次更新时间。
    /// </summary>
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>
    /// 获取附加在会话上的自定义元数据。
    /// </summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } =
        new Dictionary<string, string>();
}
