namespace ReActAgent.Core.Sessions;

/// <summary>
/// 标识会话存储的落地方式。
/// </summary>
public enum SessionStorageMode
{
    /// <summary>
    /// 内存存储：进程退出即丢失，无磁盘副作用。
    /// </summary>
    Memory = 0,

    /// <summary>
    /// 文件存储：会话落盘，进程重启后可续接。
    /// </summary>
    FileSystem = 1,
}
