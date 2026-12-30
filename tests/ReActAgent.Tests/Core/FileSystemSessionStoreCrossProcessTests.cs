namespace ReActAgent.Tests.Core;

using System.Diagnostics;
using System.Text;
using ReActAgent.Core.Sessions;

/// <summary>
/// 验证会话存储在**跨进程**场景下的互斥与续接。
/// </summary>
/// <remarks>
/// <para>同进程内的并发用例无法暴露跨进程问题：进程内的信号量会掩盖文件锁的失效。
/// 本类借助 <c>ReActAgent.SessionProbe</c> 工程启动真实子进程独占锁文件，
/// 验证父进程会等待而不是并发进入。</para>
/// <para>探针工程未构建时用例直接返回（不做断言），避免在缺少辅助工程的
/// 环境里产生假失败。</para>
/// </remarks>
public sealed class FileSystemSessionStoreCrossProcessTests
{
    [Fact]
    public async Task UpdateAsync_另一个进程持有锁_等待其释放后再写入()
    {
        var probePath = LocateProbeAssembly();

        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "cross-process",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });

        var lockPath = Directory.GetFiles(sandbox.Root, "*.lock").Single();

        using var probe = StartProbe(probePath, lockPath, 1500);

        await WaitForProbeLockAsync(probe);

        var startedAt = DateTimeOffset.UtcNow;
        var updated = await store.UpdateAsync("cross-process", session => session with
        {
            Messages = [.. session.Messages, ChatMessage.User("父进程写入")]
        });

        var elapsed = DateTimeOffset.UtcNow - startedAt;

        await probe.WaitForExitAsync();

        // 父进程必须等到子进程释放锁之后才写入。
        elapsed.Should().BeGreaterThan(TimeSpan.FromMilliseconds(300));
        updated.Messages.Should().ContainSingle(m => m.Content == "父进程写入");
    }

    [Fact]
    public async Task GetOrCreateAsync_另一个进程持有锁_等待其释放后再创建会话()
    {
        var probePath = LocateProbeAssembly();

        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        // 先建一次会话让锁文件落地，随后删掉会话文件：
        // 制造"会话不存在、但锁已被别的进程持有"的局面。
        await store.SaveAsync(new AgentSession
        {
            SessionId = "create-race",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });

        var sessionFile = Directory.GetFiles(sandbox.Root, "*.json").Single();
        var lockPath = Directory.GetFiles(sandbox.Root, "*.lock").Single();
        File.Delete(sessionFile);

        using var probe = StartProbe(probePath, lockPath, 1500);

        await WaitForProbeLockAsync(probe);

        var createTask = store.GetOrCreateAsync("create-race");

        var completed = await Task.WhenAny(createTask, Task.Delay(300));

        // 创建路径必须走会话锁：不持锁时它会直接写盘返回，
        // 写入可能落在其它进程的更新之后，把刚写入的消息覆盖掉。
        completed.Should().NotBe(createTask, "创建会话时必须等待其它进程释放会话锁");

        await probe.WaitForExitAsync();

        var created = await createTask;
        created.SessionId.Should().Be("create-race");
    }

    [Fact]
    public async Task 会话文件在另一个进程写入后可被读取_跨进程续接可用()
    {
        var probePath = LocateProbeAssembly();

        using var sandbox = new TempSandbox();

        // 先由当前进程写出会话，随后用另一个进程读取同一个文件。
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);
        await store.SaveAsync(new AgentSession
        {
            SessionId = "resume",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            // 用 ASCII 内容：落盘 JSON 会把非 ASCII 字符转义成 \uXXXX，
            // 直接按原始文本断言会误判。
            Messages = [ChatMessage.User("hello-from-another-process")]
        });

        var sessionFile = Directory.GetFiles(sandbox.Root, "*.json").Single();
        var output = await RunProbeForReadAsync(probePath, sessionFile);

        output.Should().Contain("hello-from-another-process");
    }

    /// <summary>
    /// 定位跨进程探针的可执行产物。
    /// </summary>
    /// <returns>探针程序集路径。</returns>
    /// <exception cref="InvalidOperationException">探针未构建时抛出。</exception>
    /// <remarks>
    /// 探针是测试工程的构建依赖，正常情况下必然存在；
    /// 找不到说明构建出了问题——此时必须让用例失败，
    /// 否则跨进程互斥会在"空跑通过"的情况下被误认为已验证。
    /// </remarks>
    private static string LocateProbeAssembly()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            foreach (var configuration in new[] { "Debug", "Release" })
            {
                var candidate = Path.Combine(
                    directory.FullName,
                    "tests",
                    "ReActAgent.SessionProbe",
                    "bin",
                    configuration,
                    "net10.0",
                    "ReActAgent.SessionProbe.dll");

                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "未找到跨进程锁探针（tests/ReActAgent.SessionProbe）。"
            + "探针是本测试工程的构建依赖，请先执行 dotnet build 整个解决方案。");
    }

    private static Process StartProbe(string probePath, string lockPath, int holdMilliseconds)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        info.ArgumentList.Add(probePath);
        info.ArgumentList.Add(lockPath);
        info.ArgumentList.Add(holdMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture));

        var process = Process.Start(info)
                      ?? throw new InvalidOperationException("无法启动会话锁探针进程。");

        return process;
    }

    private static async Task WaitForProbeLockAsync(Process probe)
    {
        // 探针启动后会先打印 LOCKED；读不到说明子进程没起来，直接失败比超时更清楚。
        var line = await probe.StandardOutput.ReadLineAsync().ConfigureAwait(false);

        line.Should().Be("LOCKED");
    }

    private static async Task<string> RunProbeForReadAsync(string probePath, string sessionFile)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        info.ArgumentList.Add(probePath);
        info.ArgumentList.Add("--read");
        info.ArgumentList.Add(sessionFile);

        using var process = Process.Start(info)
                            ?? throw new InvalidOperationException("无法启动会话读取探针进程。");

        var output = await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
        await process.WaitForExitAsync().ConfigureAwait(false);

        return output;
    }
}
