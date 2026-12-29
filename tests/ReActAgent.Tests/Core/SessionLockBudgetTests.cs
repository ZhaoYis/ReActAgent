namespace ReActAgent.Tests.Core;

using ReActAgent.Core.Sessions;

/// <summary>
/// 验证跨进程锁等待预算的换算边界。
/// </summary>
public sealed class SessionLockBudgetTests
{
    [Fact]
    public async Task AcquireAsync_预算极大_不会因整数溢出而立即失败()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions
        {
            StoragePath = sandbox.Root,
            MaxSessionFileBytes = 1024 * 1024,
            TimeToLive = TimeSpan.Zero,
            LockTimeout = TimeSpan.FromDays(30),
        }), null, null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "big-budget",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        });

        // 预算极大时不应被换算成"零次重试"：更新必须能正常完成。
        var updated = await store.UpdateAsync(
            "big-budget",
            session => session with { Messages = [ChatMessage.User("写入")] });

        updated.Messages.Should().ContainSingle(m => m.Content == "写入");
    }
}
