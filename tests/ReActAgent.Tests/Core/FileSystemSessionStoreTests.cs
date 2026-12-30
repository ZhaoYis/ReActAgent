namespace ReActAgent.Tests.Core;

using System.Text;
using System.Text.Json.Nodes;
using Abstractions.Exceptions;
using ReActAgent.Core.Sessions;

/// <summary>
/// 验证基于文件的会话存储实现。
/// </summary>
public sealed class FileSystemSessionStoreTests
{
    [Fact]
    public async Task SaveAsync_写入会话_重新读取内容一致()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        var session = new AgentSession
        {
            SessionId = "s1",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages =
            [
                ChatMessage.System("你是助手"),
                ChatMessage.User("你好"),
                ChatMessage.Assistant("在",
                    [new ToolCall { Id = "c1", FunctionName = "calc", ArgumentsJson = "{\"a\":1}" }]),
                ChatMessage.Tool("c1", "结果")
            ]
        };

        await store.SaveAsync(session);

        var loaded = await store.GetOrCreateAsync("s1");

        loaded.SessionId.Should().Be("s1");
        loaded.Messages.Should().HaveCount(4);
        loaded.Messages[0].Role.Should().Be(ChatRole.System);
        loaded.Messages[2].ToolCalls.Should().ContainSingle()
            .Which.FunctionName.Should().Be("calc");
        loaded.Messages[3].ToolCallId.Should().Be("c1");
    }

    [Fact]
    public async Task SaveAsync_中文内容_文件按UTF8原文写出()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);
        var session = new AgentSession
        {
            SessionId = "s-zh",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages = [ChatMessage.User("你是「小艺」")]
        };

        await store.SaveAsync(session);

        var path = Directory.GetFiles(sandbox.Root, "*.json").Should().ContainSingle().Subject;
        var bytes = await File.ReadAllBytesAsync(path);
        var text = Encoding.UTF8.GetString(bytes);

        text.Should().Contain("你是「小艺」");
        text.Should().NotContain("\\u4F60");
        bytes.Should().Equal(Encoding.UTF8.GetBytes(text));
    }

    [Fact]
    public async Task GetOrCreateAsync_会话不存在_创建空会话并落盘()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        var created = await store.GetOrCreateAsync("fresh");

        created.SessionId.Should().Be("fresh");
        created.Messages.Should().BeEmpty();

        Directory.GetFiles(sandbox.Root, "*.json").Should().ContainSingle();
    }

    [Fact]
    public async Task 会话标识含路径穿越_文件仍落在存储目录内()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "../../escape",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });

        var files = Directory.GetFiles(sandbox.Root, "*.json");
        files.Should().ContainSingle();
        Path.GetDirectoryName(files[0]).Should().Be(sandbox.Root);

        var loaded = await store.GetOrCreateAsync("../../escape");
        loaded.SessionId.Should().Be("../../escape");
    }

    [Fact]
    public async Task UpdateAsync_并发更新同一会话_消息不丢失()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        var tasks = Enumerable.Range(0, 20)
            .Select(i => store.UpdateAsync("concurrent", session => session with
            {
                Messages = [.. session.Messages, ChatMessage.User($"消息{i}")]
            }))
            .ToArray();

        await Task.WhenAll(tasks);

        var loaded = await store.GetOrCreateAsync("concurrent");
        loaded.Messages.Should().HaveCount(20);
    }

    [Fact]
    public async Task UpdateAsync_基于最新快照更新_保留并发写入的消息()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        await store.UpdateAsync("s", session => session with
        {
            Messages = [ChatMessage.User("第一条")]
        });

        var updated = await store.UpdateAsync("s", session => session with
        {
            Messages = [.. session.Messages, ChatMessage.User("第二条")]
        });

        updated.Messages.Should().HaveCount(2);

        var loaded = await store.GetOrCreateAsync("s");
        loaded.Messages.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetOrCreateAsync_文件损坏_抛出存储异常而非返回空会话()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "broken",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });

        var path = Directory.GetFiles(sandbox.Root, "*.json").Single();
        await File.WriteAllTextAsync(path, "{ 这不是合法 JSON");

        var act = async () => await store.GetOrCreateAsync("broken");

        await act.Should().ThrowAsync<SessionStorageException>();
    }

    [Fact]
    public async Task GetOrCreateAsync_会话已过期_按不存在处理()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions
        {
            StoragePath = sandbox.Root,
            MaxSessionFileBytes = 1024 * 1024,
            TimeToLive = TimeSpan.FromMinutes(5)
        }), null, null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "old",
            CreatedAt = DateTimeOffset.UtcNow.AddHours(-2),
            UpdatedAt = DateTimeOffset.UtcNow.AddHours(-2)
        });

        // 把落盘文件里的更新时间改到过期区间，模拟长期未访问的历史会话。
        var path = Directory.GetFiles(sandbox.Root, "*.json").Single();
        var node = JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        node["UpdatedAt"] = DateTimeOffset.UtcNow.AddHours(-2).ToString("O");
        await File.WriteAllTextAsync(path, node.ToJsonString());

        var loaded = await store.GetOrCreateAsync("old");

        loaded.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_内容超出体积上限_抛出存储异常()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions
        {
            StoragePath = sandbox.Root,
            MaxSessionFileBytes = 64,
            TimeToLive = TimeSpan.Zero
        }), null, null, null);

        var act = async () => await store.SaveAsync(new AgentSession
        {
            SessionId = "big",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages = [ChatMessage.User(new string('x', 500))]
        });

        await act.Should().ThrowAsync<SessionStorageException>();
    }

    [Fact]
    public async Task ListSessionIdsAsync_返回全部会话标识()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        await store.SaveAsync(new AgentSession { SessionId = "a", CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow });
        await store.SaveAsync(new AgentSession { SessionId = "b", CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow });

        var ids = await store.ListSessionIdsAsync();

        ids.Should().BeEquivalentTo(["a", "b"]);
    }

    [Fact]
    public async Task ListSessionIdsAsync_会话文件很大_仍能正确列出标识()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        // 会话体积远大于读取缓冲：列举只读文件头部也能拿到标识。
        var messages = Enumerable.Range(0, 5000)
            .Select(i => ChatMessage.User($"消息-{i}-填充填充填充填充填充填充填充"))
            .ToArray();

        await store.SaveAsync(new AgentSession
        {
            SessionId = "big",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages = messages
        });

        var ids = await store.ListSessionIdsAsync();

        ids.Should().BeEquivalentTo(["big"]);
    }

    [Fact]
    public async Task RemoveAsync_删除已存在会话_返回true且不再列出()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        await store.SaveAsync(new AgentSession { SessionId = "a", CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow });

        var removed = await store.RemoveAsync("a");

        removed.Should().BeTrue();
        (await store.ListSessionIdsAsync()).Should().BeEmpty();
        (await store.RemoveAsync("a")).Should().BeFalse();
    }

    [Fact]
    public async Task 释放锁后_锁文件仍然保留_避免并发进程各自建锁导致互斥失效()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "locked",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });

        // 锁文件若随释放被删除，并发进程会各自建出不同的锁文件，互斥随之失效。
        Directory.GetFiles(sandbox.Root, "*.lock").Should().ContainSingle();
    }

    [Fact]
    public async Task 挂起状态_落盘后重新读取仍然保留()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "suspended",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages = [ChatMessage.User("开始")],
            State = AgentSessionState.Suspended,
            PendingToolCall = new ToolCall
            {
                Id = "call_1",
                FunctionName = "ask_user",
                ArgumentsJson = """{"question":"哪个？"}"""
            }
        });

        // 跨进程续跑的前提：挂起信息必须真的落在磁盘上。
        var loaded = await store.GetOrCreateAsync("suspended");

        loaded.State.Should().Be(AgentSessionState.Suspended);
        loaded.PendingToolCall.Should().NotBeNull();
        loaded.PendingToolCall!.Id.Should().Be("call_1");
        loaded.PendingToolCall.FunctionName.Should().Be("ask_user");
    }

    [Fact]
    public async Task 元数据_往返后保持不变()
    {
        using var sandbox = new TempSandbox();
        var store = new FileSystemSessionStore(Options.Create(new SessionOptions { StoragePath = sandbox.Root }), null,
            null, null);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "meta",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Metadata = new Dictionary<string, string> { ["grant.tools"] = "calc" }
        });

        var loaded = await store.GetOrCreateAsync("meta");

        loaded.Metadata.Should().ContainKey("grant.tools").WhoseValue.Should().Be("calc");
    }
}
