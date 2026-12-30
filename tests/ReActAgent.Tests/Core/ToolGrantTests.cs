namespace ReActAgent.Tests.Core;

using System.Text.Json;
using Abstractions;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Sessions;

/// <summary>
/// 验证会话级工具授权的行为。
/// </summary>
public sealed class ToolGrantTests
{
    [Fact]
    public async Task GrantAsync_授权后_查询结果为已授权()
    {
        var grants =
            new SessionMetadataGrantStore(Wrap(new InMemorySessionStore(Options.Create(new SessionOptions()), null,
                null, null)));

        await grants.GrantAsync("s1", "write_file");

        (await grants.IsGrantedAsync("s1", "write_file")).Should().BeTrue();
        (await grants.IsGrantedAsync("s1", "run_shell")).Should().BeFalse();
    }

    [Fact]
    public async Task 授权只对同一会话生效()
    {
        var grants =
            new SessionMetadataGrantStore(Wrap(new InMemorySessionStore(Options.Create(new SessionOptions()), null,
                null, null)));

        await grants.GrantAsync("s1", "write_file");

        (await grants.IsGrantedAsync("s2", "write_file")).Should().BeFalse();
    }

    [Fact]
    public async Task RevokeAsync_撤销后_查询结果为未授权()
    {
        var grants =
            new SessionMetadataGrantStore(Wrap(new InMemorySessionStore(Options.Create(new SessionOptions()), null,
                null, null)));

        await grants.GrantAsync("s1", "write_file");
        await grants.RevokeAsync("s1", "write_file");

        (await grants.IsGrantedAsync("s1", "write_file")).Should().BeFalse();
    }

    [Fact]
    public async Task 重复授权同一工具_不会产生重复条目()
    {
        var grants =
            new SessionMetadataGrantStore(Wrap(new InMemorySessionStore(Options.Create(new SessionOptions()), null,
                null, null)));

        await grants.GrantAsync("s1", "write_file");
        await grants.GrantAsync("s1", "write_file");

        (await grants.IsGrantedAsync("s1", "write_file")).Should().BeTrue();
    }

    [Fact]
    public async Task 已授权工具_跳过人工确认()
    {
        var sessions = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var grants = new SessionMetadataGrantStore(Wrap(sessions));
        await grants.GrantAsync("s1", "mutating");

        var tool = new MutatingStubTool();
        var confirmation = new CountingConfirmationProvider();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, confirmation, grants,
                Options.Create(new ToolApprovalOptions { RequireApproval = true })));

        var results = await executor.ExecuteAsync(
            [
                new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" }
            ],
            "s1");

        confirmation.Calls.Should().Be(0);
        tool.Calls.Should().HaveCount(1);
        results[0].IsError.Should().BeFalse();
    }

    [Fact]
    public async Task 未授权工具_仍然需要人工确认()
    {
        var sessions = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var grants = new SessionMetadataGrantStore(Wrap(sessions));

        var tool = new MutatingStubTool();
        var confirmation = new CountingConfirmationProvider();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, confirmation, grants,
                Options.Create(new ToolApprovalOptions { RequireApproval = true })));

        await executor.ExecuteAsync(
            [
                new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" }
            ],
            "s1");

        confirmation.Calls.Should().Be(1);
    }

    /// <summary>
    /// 把单个会话存储包成工厂。
    /// </summary>
    /// <param name="sessions">会话存储。</param>
    /// <returns>只含该存储的工厂。</returns>
    private static ISessionStoreFactory Wrap(ISessionStore sessions)
    {
        return new SessionStoreFactory(
            [sessions],
            Options.Create(new SessionOptions { Storage = sessions.Mode }));
    }

    private sealed class CountingConfirmationProvider : IConfirmationProvider
    {
        public int Calls { get; private set; }

        public Task<bool> ConfirmAsync(ToolCall call, CancellationToken ct = default)
        {
            _ = ct;
            Calls++;
            return Task.FromResult(true);
        }
    }

    private sealed class MutatingStubTool : ITool, IToolRiskMetadata
    {
        public List<ToolCall> Calls { get; } = [];

        public string Name => "mutating";

        public string Description => "测试用工具。";

        /// <summary>
        /// 获取工具当前是否可用。
        /// </summary>
        public bool IsAvailable => true;

        public JsonElement ParametersSchema =>
            JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement.Clone();

        public ToolRisk GetRisk(ToolCall call)
        {
            return ToolRisk.Mutating;
        }

        public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
        {
            _ = ct;
            Calls.Add(call);
            return Task.FromResult(ToolResult.Success(call.Id, "ok"));
        }
    }
}
