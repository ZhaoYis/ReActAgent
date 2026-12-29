namespace ReActAgent.Tests.Core;

using System.Diagnostics;

using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Core.Sessions;

/// <summary>
/// 验证会话锁的路径规则与等待预算。
/// </summary>
public sealed class SessionLockTests
{
    [Fact]
    public async Task GetLockPath_锁文件与会话文件同目录_命名规则稳定()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null, null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "locks",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        });

        var sessionFile = Directory.GetFiles(sandbox.Root, "*.json").Single();
        var lockFile = Directory.GetFiles(sandbox.Root, "*.lock").Single();

        Path.GetDirectoryName(lockFile).Should().Be(Path.GetDirectoryName(sessionFile));
        lockFile.Should().Be(sessionFile + ".lock");
    }

    [Fact]
    public async Task AcquireAsync_等待预算耗尽_抛出存储异常而不是无限等待()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions
        {
            StoragePath = sandbox.Root,
            MaxSessionFileBytes = 1024 * 1024,
            TimeToLive = TimeSpan.Zero,
            LockTimeout = TimeSpan.FromMilliseconds(300),
        }), null, null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "busy",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        });

        var lockFile = Directory.GetFiles(sandbox.Root, "*.lock").Single();

        // 独占锁文件，模拟另一个进程正在操作该会话。
        using var holder = new FileStream(
            lockFile,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None);

        var stopwatch = Stopwatch.StartNew();

        var act = async () => await store.UpdateAsync(
            "busy",
            session => session with { Messages = [ChatMessage.User("等待")] });

        await act.Should().ThrowAsync<SessionStorageException>();

        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }
}
