namespace ReActAgent.Core.Sessions;

/// <summary>
/// 配置会话存储的容量与存活策略。
/// </summary>
/// <remarks>
/// 对应配置文件的 <c>Session</c> 段。所有参数只影响默认的
/// <see cref="InMemorySessionStore"/>；替换为其它 <c>ISessionStore</c> 实现后，
/// 具体容量语义由该实现自行定义。
/// </remarks>
public sealed class SessionOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Session";

    /// <summary>
    /// 获取或设置会话存储的落地方式。
    /// </summary>
    /// <remarks>
    /// 默认使用内存存储：进程退出即丢失，但没有任何磁盘副作用。
    /// 需要跨进程续接时显式改为 <see cref="SessionStorageMode.FileSystem"/>。
    /// </remarks>
    public SessionStorageMode Storage { get; set; } = SessionStorageMode.Memory;

    /// <summary>
    /// 获取或设置文件存储的根目录。
    /// </summary>
    /// <remarks>
    /// 只在 <see cref="Storage"/> 为 <see cref="SessionStorageMode.FileSystem"/> 时生效。
    /// 目录不存在时自动创建；会话文件名由会话标识派生，不直接使用标识拼路径。
    /// </remarks>
    public string StoragePath { get; set; } = "./.sessions";

    /// <summary>
    /// 获取或设置单个会话文件允许的最大字节数。
    /// </summary>
    /// <remarks>
    /// 超出上限时写入失败并抛出异常，不会静默丢弃历史。
    /// </remarks>
    public int MaxSessionFileBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>
    /// 获取或设置同时保留的会话数量上限。
    /// </summary>
    /// <remarks>
    /// 超出上限时按最早创建的会话优先淘汰，防止长时间运行的进程内存无限增长。
    /// 小于 1 的值按 1 处理。
    /// </remarks>
    public int MaxSessions { get; set; } = 1000;

    /// <summary>
    /// 获取或设置单个会话可保留的最大消息条数。
    /// </summary>
    /// <remarks>
    /// 超出上限时按最早的消息优先截断。小于 1 的值按 1 处理。
    /// </remarks>
    public int MaxMessagesPerSession { get; set; } = 500;

    /// <summary>
    /// 获取或设置会话的存活时长。
    /// </summary>
    /// <remarks>
    /// 超时的会话在下次访问时视为不存在并重建。
    /// <see cref="TimeSpan.Zero"/> 表示永不过期。
    /// </remarks>
    public TimeSpan TimeToLive { get; set; } = TimeSpan.FromHours(24);
}
