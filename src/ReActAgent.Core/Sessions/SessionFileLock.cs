using ReActAgent.Abstractions.Exceptions;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 会话文件的跨进程排他锁。
/// </summary>
/// <remarks>
/// <para><b>为什么用文件锁：</b>同一台机器上可能有多个进程（多实例宿主、CLI 并行运行）
/// 同时续接同一个会话；进程内的锁无法约束它们。</para>
/// <para><b>锁文件常驻：</b>锁文件在释放后**不删除**。
/// 删除会让并发进程各自建出不同的锁文件，从而同时持锁，互斥直接失效。
/// 锁文件是零字节级的小文件，长期保留的成本可以忽略。</para>
/// <para><b>线程安全：</b>本类每个实例只对应一次加锁；跨线程共享需由调用方保证。</para>
/// </remarks>
internal sealed class SessionFileLock : IDisposable
{
    /// <summary>
    /// 获取跨进程加锁失败时的重试间隔。
    /// </summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// 由锁文件路径推导会话锁文件路径。
    /// </summary>
    /// <param name="sessionFilePath">会话文件路径。</param>
    /// <returns>锁文件路径；与会话文件同目录。</returns>
    /// <remarks>
    /// 路径推导放在这里而不是存储实现里：锁的生命周期与命名规则都归锁自己管，
    /// 存储实现只需给出会话文件路径。
    /// </remarks>
    public static string GetLockPath(string sessionFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionFilePath);

        return sessionFilePath + ".lock";
    }

    private readonly FileStream _stream;
    private bool _disposed;

    private SessionFileLock(FileStream stream)
    {
        _stream = stream;
    }

    /// <summary>
    /// 尝试获取锁文件的排他访问权。
    /// </summary>
    /// <param name="path">锁文件路径。</param>
    /// <param name="sessionId">会话标识；用于错误说明。</param>
    /// <param name="timeout">等待其它进程释放锁的最长时间。</param>
    /// <param name="ct">取消令牌，用于中止等待。</param>
    /// <returns>已持有的锁；调用方负责释放。</returns>
    /// <exception cref="SessionStorageException">在等待预算耗尽后仍无法加锁时抛出。</exception>
    public static async Task<SessionFileLock> AcquireAsync(
        string path,
        string sessionId,
        TimeSpan timeout,
        CancellationToken ct)
    {
        // 用 long 计算并钳制上限：timeout 极大时直接转 int 会溢出成负数，
        // 那样预算会被误判成"立刻失败"。
        var attempts = (long)Math.Ceiling(timeout / RetryDelay);
        var maxAttempts = (int)Math.Clamp(attempts, 1, int.MaxValue);

        for (var attempt = 0; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                // FileShare.None 会让其他进程无法打开该文件：这是跨进程互斥的关键。
                var stream = new FileStream(
                    path,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 1);

                SessionFilePermissions.RestrictFile(path);

                return new SessionFileLock(stream);
            }
            catch (IOException) when (attempt < maxAttempts)
            {
                // 另一个进程正持有该会话的锁：稍候重试。
                await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
            }
            catch (IOException ex)
            {
                throw new SessionStorageException(
                    $"会话 {sessionId} 的文件锁获取失败（等待 {timeout.TotalSeconds:0.##} 秒后仍被占用）：{ex.Message}", ex)
                {
                    SessionId = sessionId,
                };
            }
        }
    }

    /// <summary>
    /// 释放锁。
    /// </summary>
    /// <remarks>
    /// 锁文件本身不删除：删除会让并发进程建出不同的锁文件，互斥随之失效。
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stream.Dispose();
    }
}
