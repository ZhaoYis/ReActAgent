using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 基于文件系统的会话存储实现。
/// </summary>
public sealed class FileSystemSessionStore : SessionStoreBase
{
    private readonly string _rootPath;
    private readonly long _maxSessionFileBytes;
    private readonly int _maxMessagesPerSession;
    private readonly TimeSpan _timeToLive;
    private readonly TimeSpan _lockTimeout;
    private readonly SessionFileCodec _codec = new();
    private readonly FileSystemSessionLockState _locks;

    /// <summary>
    /// 使用会话配置初始化存储。
    /// </summary>
    /// <param name="options">
    /// 会话配置；提供存放目录、单文件体积上限、存活时长、单会话消息上限、锁等待上限与压缩阈值。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="ArgumentException">存放目录为空时抛出。</exception>
    /// <remarks>
    /// 存放目录在首次写入时才创建：构造阶段不产生文件系统副作用，
    /// 未启用文件存储的宿主不会留下空目录。
    /// </remarks>
    public FileSystemSessionStore(IOptions<SessionOptions> options)
        : this(options, new FileSystemSessionLockState(), summarizer: null, trace: null, logger: null)
    {
    }

    /// <summary>
    /// 使用共享锁状态初始化存储。
    /// </summary>
    /// <param name="options">
    /// 会话配置；提供存放目录、单文件体积上限、存活时长、单会话消息上限、锁等待上限与压缩阈值。
    /// </param>
    /// <param name="locks">跨请求共享的进程内锁条带。</param>
    /// <param name="summarizer">摘要生成器；未提供或压缩阈值小于 1 时不压缩。</param>
    /// <param name="trace">轨迹输出目标；用于记录摘要内容。</param>
    /// <param name="logger">日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 或 <paramref name="locks"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="ArgumentException">存放目录为空时抛出。</exception>
    internal FileSystemSessionStore(
        IOptions<SessionOptions> options,
        FileSystemSessionLockState locks,
        IMessageSummarizer? summarizer,
        ITraceSink? trace,
        ILogger<FileSystemSessionStore>? logger)
        : base(options, summarizer, trace, logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(locks);

        var value = options.Value;

        ArgumentException.ThrowIfNullOrWhiteSpace(value.StoragePath);

        _locks = locks;
        _rootPath = Path.GetFullPath(value.StoragePath);
        _maxSessionFileBytes = value.MaxSessionFileBytes > 0 ? value.MaxSessionFileBytes : long.MaxValue;
        _maxMessagesPerSession = value.MaxMessagesPerSession;
        _timeToLive = value.TimeToLive;
        _lockTimeout = value.LockTimeout > TimeSpan.Zero
            ? value.LockTimeout
            : TimeSpan.FromSeconds(10);
    }

    /// <summary>
    /// 获取该实现对应的存储方式。
    /// </summary>
    public override SessionStorageMode Mode => SessionStorageMode.FileSystem;

    /// <summary>
    /// 获取会话文件的存放目录。
    /// </summary>
    public string RootPath => _rootPath;
    /// <summary>
    /// 确保存放目录存在且权限受限。
    /// </summary>
    /// <remarks>
    /// 目录权限收紧是安全要求：会话内容可能含敏感信息。
    /// 每次写入前都确认目录已被创建并收紧权限。
    /// </remarks>
    private void EnsureRootDirectory()
    {
        if (Directory.Exists(_rootPath))
        {
            return;
        }

        Directory.CreateDirectory(_rootPath);
        SessionFilePermissions.RestrictDirectory(_rootPath);
    }

    /// <summary>
    /// 获取指定会话；会话不存在时创建一个空会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话快照。</returns>
    /// <exception cref="SessionStorageException">会话文件损坏或读写失败时抛出。</exception>
    public override async Task<AgentSession> GetOrCreateAsync(string sessionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        ct.ThrowIfCancellationRequested();

        var path = GetSessionPath(sessionId);

        if (File.Exists(path))
        {
            var existing = await ReadAsync(path, sessionId, ct).ConfigureAwait(false);

            if (!IsExpired(existing))
            {
                return existing;
            }
        }

        // 创建路径必须持锁：不持锁时本进程写入的空会话可能落在其它进程的更新写入之后，
        // 把刚写入的消息覆盖掉——整段历史就此消失。
        using var gate = await AcquireLockAsync(sessionId, ct).ConfigureAwait(false);

        // 持锁后二次确认：等锁期间可能已有别的进程创建了这个会话。
        if (File.Exists(path))
        {
            var existing = await ReadAsync(path, sessionId, ct).ConfigureAwait(false);

            if (!IsExpired(existing))
            {
                return existing;
            }
        }

        var now = DateTimeOffset.UtcNow;
        var created = new AgentSession
        {
            SessionId = sessionId,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await WriteAsync(path, created, ct).ConfigureAwait(false);

        return created;
    }

    /// <summary>
    /// 保存会话快照，覆盖同标识的既有版本。
    /// </summary>
    /// <param name="session">待保存的会话快照。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>表示异步保存操作的任务。</returns>
    /// <exception cref="SessionStorageException">会话文件超出体积上限或写入失败时抛出。</exception>
    public override async Task SaveAsync(AgentSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        ct.ThrowIfCancellationRequested();

        var compressed = await CompressAsync(session, ct).ConfigureAwait(false);
        var path = GetSessionPath(compressed.SessionId);

        using var gate = await AcquireLockAsync(compressed.SessionId, ct).ConfigureAwait(false);

        var trimmed = compressed with
        {
            Messages = TrimMessages(compressed.Messages),
            UpdatedAt = DateTimeOffset.UtcNow,
        };

        await WriteAsync(path, trimmed, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 以原子方式更新指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="updater">基于当前会话产生新会话的更新函数。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>更新后的会话快照。</returns>
    /// <exception cref="SessionStorageException">会话文件损坏或读写失败时抛出。</exception>
    public override async Task<AgentSession> UpdateAsync(
        string sessionId,
        Func<AgentSession, AgentSession> updater,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(updater);

        ct.ThrowIfCancellationRequested();

        var path = GetSessionPath(sessionId);
        AgentSession updated;

        using (var gate = await AcquireLockAsync(sessionId, ct).ConfigureAwait(false))
        {
            AgentSession current;

            if (File.Exists(path))
            {
                current = await ReadAsync(path, sessionId, ct).ConfigureAwait(false);

                if (IsExpired(current))
                {
                    current = new AgentSession
                    {
                        SessionId = sessionId,
                        CreatedAt = DateTimeOffset.UtcNow,
                        UpdatedAt = DateTimeOffset.UtcNow,
                    };
                }
            }
            else
            {
                current = new AgentSession
                {
                    SessionId = sessionId,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow,
                };
            }

            // updater 只允许被调用一次：它可能包含有副作用的逻辑。
            var proposed = updater(current);
            updated = proposed with
            {
                Messages = TrimMessages(proposed.Messages),
                UpdatedAt = DateTimeOffset.UtcNow,
            };

            await WriteAsync(path, updated, ct).ConfigureAwait(false);
        }

        if (SummarizeAfterMessages < 1)
        {
            return updated;
        }

        var compressed = await CompressAsync(updated, ct).ConfigureAwait(false);

        if (ReferenceEquals(compressed, updated))
        {
            return updated;
        }

        using var rewrite = await AcquireLockAsync(sessionId, ct).ConfigureAwait(false);

        if (!File.Exists(path))
        {
            return updated;
        }

        var currentAfter = await ReadAsync(path, sessionId, ct).ConfigureAwait(false);

        if (currentAfter.UpdatedAt != updated.UpdatedAt)
        {
            return currentAfter;
        }

        var replaced = compressed with
        {
            Messages = TrimMessages(compressed.Messages),
            UpdatedAt = DateTimeOffset.UtcNow,
        };

        await WriteAsync(path, replaced, ct).ConfigureAwait(false);

        return replaced;
    }

    /// <summary>
    /// 列出当前全部会话标识。
    /// </summary>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话标识集合；无法解析的文件会被跳过。</returns>
    /// <remarks>
    /// 列举只读取每个会话文件的头部：会话标识紧跟在版本号之后，
    /// 没必要把整个会话（可达几 MB）读进内存。
    /// 头部读不到标识时回落到整文件读取，保证结果与全量读取一致。
    /// </remarks>
    public override async Task<IReadOnlyList<string>> ListSessionIdsAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var ids = new List<string>();

        // 目录可能尚未创建：没有任何会话写入过时，不应因列举而失败。
        if (!Directory.Exists(_rootPath))
        {
            return ids;
        }

        foreach (var file in Directory.EnumerateFiles(_rootPath, "*.json"))
        {
            ct.ThrowIfCancellationRequested();

            var id = await ReadSessionIdAsync(file, ct).ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(id))
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    /// <summary>
    /// 从会话文件中读取会话标识。
    /// </summary>
    /// <param name="file">会话文件路径。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的读取。</param>
    /// <returns>会话标识；读不出时返回 <see langword="null"/>。</returns>
    private async Task<string?> ReadSessionIdAsync(string file, CancellationToken ct)
    {
        try
        {
            await using var stream = new FileStream(
                file,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            var id = SessionFileCodec.TryReadSessionId(stream);

            if (id is not null)
            {
                return id;
            }
        }
        catch (IOException)
        {
            // 单个文件读不出来不应让列举整体失败。
            return null;
        }

        // 头部没读到标识：回落到整文件读取。
        try
        {
            var content = await File.ReadAllTextAsync(file, ct).ConfigureAwait(false);
            return SessionFileCodec.TryReadSessionId(content);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// 删除指定会话。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的存储访问。</param>
    /// <returns>会话原本存在返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public override async Task<bool> RemoveAsync(string sessionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        ct.ThrowIfCancellationRequested();

        var path = GetSessionPath(sessionId);

        using var gate = await AcquireLockAsync(sessionId, ct).ConfigureAwait(false);

        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);

        return true;
    }

    /// <summary>
    /// 计算会话文件路径。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <returns>会话文件的绝对路径。</returns>
    private string GetSessionPath(string sessionId)
    {
        var path = Path.GetFullPath(Path.Combine(_rootPath, BuildFileName(sessionId)));

        // 文件名完全由本类生成，这里再做一次前缀校验：拒绝落到目录之外的路径。
        if (!path.StartsWith(_rootPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new SessionStorageException($"会话 {sessionId} 的存储路径超出了存储目录范围。")
            {
                SessionId = sessionId,
            };
        }

        return path;
    }

    /// <summary>
    /// 由会话标识构造安全的文件名。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <returns>文件名（不含目录）。</returns>
    /// <remarks>
    /// 文件名 = 可读前缀 + 摘要。摘要保证唯一性与不可逆性，
    /// 前缀只用于让运维在目录里认出大致是哪个会话，不参与寻址。
    /// </remarks>
    private static string BuildFileName(string sessionId)
    {
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sessionId))).ToLowerInvariant();
        var slug = new string(sessionId
            .Take(12)
            .Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')
            .ToArray());

        if (slug.Length == 0)
        {
            slug = "session";
        }

        return $"{slug}-{digest}.json";
    }

    /// <summary>
    /// 读取并解析会话文件。
    /// </summary>
    private async Task<AgentSession> ReadAsync(string path, string sessionId, CancellationToken ct)
    {
        string content;

        try
        {
            content = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SessionStorageException($"会话 {sessionId} 的文件读取失败：{ex.Message}", ex)
            {
                SessionId = sessionId,
            };
        }

        try
        {
            return _codec.Deserialize(content);
        }
        catch (SessionStorageException ex)
        {
            throw new SessionStorageException($"会话 {sessionId} 的文件已损坏：{ex.Message}", ex)
            {
                SessionId = sessionId,
            };
        }
    }

    /// <summary>
    /// 把会话快照原子地写入磁盘。
    /// </summary>
    private async Task WriteAsync(string path, AgentSession session, CancellationToken ct)
    {
        var json = _codec.Serialize(session);
        var bytes = Encoding.UTF8.GetByteCount(json);

        if (bytes > _maxSessionFileBytes)
        {
            throw new SessionStorageException(
                $"会话 {session.SessionId} 的内容体积 {bytes} 字节超出上限 {_maxSessionFileBytes} 字节，未写入。")
            {
                SessionId = session.SessionId,
            };
        }

        var tempPath = path + ".tmp";

        try
        {
            EnsureRootDirectory();

            await File.WriteAllTextAsync(tempPath, json, ct).ConfigureAwait(false);
            SessionFilePermissions.RestrictFile(tempPath);

            // 原子替换：目标文件要么是旧版本，要么是新版本。
            File.Move(tempPath, path, overwrite: true);
            SessionFilePermissions.RestrictFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(tempPath);

            throw new SessionStorageException($"会话 {session.SessionId} 的文件写入失败：{ex.Message}", ex)
            {
                SessionId = session.SessionId,
            };
        }
    }

    /// <summary>
    /// 获取同一会话的排他锁。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>释放锁的句柄。</returns>
    private async Task<IDisposable> AcquireLockAsync(string sessionId, CancellationToken ct)
    {
        // 进程内先串行化：同进程内的并发更新根本不需要走文件锁。
        // 用信号量而非 Monitor：Monitor 绑定线程，await 之后线程可能已变。
        var gate = _locks.LockStripes.GetOrAdd(sessionId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var lockPath = SessionFileLock.GetLockPath(GetSessionPath(sessionId));
            var fileLock = await SessionFileLock
                .AcquireAsync(lockPath, sessionId, _lockTimeout, ct)
                .ConfigureAwait(false);

            return new FileLockHandle(gate, fileLock);
        }
        catch
        {
            gate.Release();
            throw;
        }
    }

    /// <summary>
    /// 按条数裁剪会话消息。
    /// </summary>
    /// <param name="messages">待裁剪的消息集合。</param>
    /// <returns>裁剪后的消息集合。</returns>
    /// <remarks>
    /// 与内存存储使用同一套裁剪规则：按完整回合丢弃，
    /// 不会切出"工具结果找不到对应调用请求"的非法序列。
    /// </remarks>
    private IReadOnlyList<ChatMessage> TrimMessages(IReadOnlyList<ChatMessage> messages) =>
        ContextTrimmer.TrimToCount(messages, _maxMessagesPerSession);

    /// <summary>
    /// 判断会话是否已过期。
    /// </summary>
    private bool IsExpired(AgentSession session) =>
        _timeToLive > TimeSpan.Zero && DateTimeOffset.UtcNow - session.UpdatedAt > _timeToLive;

    /// <summary>
    /// 尽力删除临时文件；失败不影响主流程。
    /// </summary>
    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // 临时文件残留只占磁盘，下次写入会覆盖同名临时文件。
        }
    }

    /// <summary>
    /// 组合进程内锁与文件锁的句柄。
    /// </summary>
    private sealed class FileLockHandle : IDisposable
    {
        private readonly SemaphoreSlim _gate;
        private readonly SessionFileLock _fileLock;
        private bool _disposed;

        public FileLockHandle(SemaphoreSlim gate, SessionFileLock fileLock)
        {
            _gate = gate;
            _fileLock = fileLock;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            try
            {
                _fileLock.Dispose();
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
