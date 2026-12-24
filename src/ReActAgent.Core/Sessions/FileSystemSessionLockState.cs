using System.Collections.Concurrent;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 文件会话存储跨请求共享的进程内锁条带。
/// </summary>
internal sealed class FileSystemSessionLockState
{
    /// <summary>
    /// 获取按会话标识索引的进程内信号量。
    /// </summary>
    public ConcurrentDictionary<string, SemaphoreSlim> LockStripes { get; } = new(StringComparer.Ordinal);
}
