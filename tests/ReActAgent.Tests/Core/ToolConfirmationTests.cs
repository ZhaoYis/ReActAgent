namespace ReActAgent.Tests.Core;

using System.Text.Json;
using Abstractions.Models;
using ReActAgent.Core.Execution;

/// <summary>
/// 验证危险工具执行前的人工确认机制。
/// </summary>
public sealed class ToolConfirmationTests
{
    [Fact]
    public async Task 默认配置_有副作用的工具被拒绝_不执行()
    {
        var tool = new MutatingTool();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync([Call("mutating")]);

        // 默认没有确认器：审批能力缺失不等于默认放行。
        tool.Calls.Should().BeEmpty();
        results[0].ErrorName.Should().Be(ToolErrorNames.DeniedByApproval);
        results[0].Content.Should().Contain("没有可用的确认器");
    }

    [Fact]
    public async Task 默认配置_只读工具仍然直接执行()
    {
        var tool = new ReadOnlyTool();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync([Call("read_only")]);

        tool.Calls.Should().HaveCount(1);
        results[0].IsError.Should().BeFalse();
    }

    [Fact]
    public async Task RequireApproval关闭_工具直接执行()
    {
        var tool = new RecordingTool();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, new StubConfirmationProvider(true), null,
                Options.Create(new ToolApprovalOptions { RequireApproval = false })));

        var results = await executor.ExecuteAsync([Call("echo")]);

        tool.Calls.Should().HaveCount(1);
        results[0].IsError.Should().BeFalse();
    }

    [Fact]
    public async Task RequireApproval开启且只读工具_不触发确认直接执行()
    {
        var tool = new ReadOnlyTool();
        var confirmation = new StubConfirmationProvider(true);
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, confirmation, null,
                Options.Create(new ToolApprovalOptions { RequireApproval = true })));

        await executor.ExecuteAsync([Call("read_only")]);

        confirmation.Calls.Should().BeEmpty();
        tool.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task RequireApproval开启且确认通过_工具执行()
    {
        var tool = new MutatingTool();
        var confirmation = new StubConfirmationProvider(true);
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, confirmation, null,
                Options.Create(new ToolApprovalOptions { RequireApproval = true })));

        var results = await executor.ExecuteAsync([Call("mutating")]);

        confirmation.Calls.Should().ContainSingle();
        tool.Calls.Should().HaveCount(1);
        results[0].IsError.Should().BeFalse();
    }

    [Fact]
    public async Task RequireApproval开启且确认被拒_工具不执行并转为错误观测()
    {
        var tool = new MutatingTool();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, new StubConfirmationProvider(false), null,
                Options.Create(new ToolApprovalOptions { RequireApproval = true })));

        var results = await executor.ExecuteAsync([Call("mutating")]);

        tool.Calls.Should().BeEmpty();
        results[0].IsError.Should().BeTrue();
        results[0].ErrorName.Should().Be(ToolErrorNames.DeniedByApproval);
        results[0].Content.Should().Contain("未获允许");
    }

    [Fact]
    public async Task RequireApproval开启但没有确认器_工具被拒绝()
    {
        var tool = new MutatingTool();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, null, null,
                Options.Create(new ToolApprovalOptions { RequireApproval = true })));

        var results = await executor.ExecuteAsync([Call("mutating")]);

        tool.Calls.Should().BeEmpty();
        results[0].ErrorName.Should().Be(ToolErrorNames.DeniedByApproval);
    }

    [Fact]
    public async Task 未声明风险等级的工具_按有副作用处理需要确认()
    {
        var tool = new UnknownRiskTool();
        var confirmation = new StubConfirmationProvider(false);
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, confirmation, null,
                Options.Create(new ToolApprovalOptions { RequireApproval = true })));

        var results = await executor.ExecuteAsync([Call("unknown")]);

        confirmation.Calls.Should().ContainSingle();
        tool.Calls.Should().BeEmpty();
        results[0].ErrorName.Should().Be(ToolErrorNames.DeniedByApproval);
    }

    [Fact]
    public async Task 确认器抛出异常_按拒绝处理且不中断流程()
    {
        var tool = new MutatingTool();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, new ThrowingConfirmationProvider(), null,
                Options.Create(new ToolApprovalOptions { RequireApproval = true })));

        var results = await executor.ExecuteAsync([Call("mutating")]);

        tool.Calls.Should().BeEmpty();
        results[0].ErrorName.Should().Be(ToolErrorNames.DeniedByApproval);
    }

    private static ToolCall Call(string name)
    {
        return new ToolCall { Id = "c1", FunctionName = name, ArgumentsJson = "{}" };
    }

    private sealed class StubConfirmationProvider : IConfirmationProvider
    {
        private readonly bool _approved;

        public StubConfirmationProvider(bool approved)
        {
            _approved = approved;
        }

        public List<ToolCall> Calls { get; } = [];

        public Task<bool> ConfirmAsync(ToolCall call, CancellationToken ct = default)
        {
            Calls.Add(call);
            return Task.FromResult(_approved);
        }
    }

    private sealed class ThrowingConfirmationProvider : IConfirmationProvider
    {
        public Task<bool> ConfirmAsync(ToolCall call, CancellationToken ct = default)
        {
            throw new InvalidOperationException("确认器故障");
        }
    }

    private sealed class ReadOnlyTool : StubTool, IToolRiskMetadata
    {
        public ReadOnlyTool()
            : base("read_only")
        {
        }

        public ToolRisk GetRisk(ToolCall call)
        {
            return ToolRisk.ReadOnly;
        }
    }

    private sealed class MutatingTool : StubTool, IToolRiskMetadata
    {
        public MutatingTool()
            : base("mutating")
        {
        }

        public ToolRisk GetRisk(ToolCall call)
        {
            return ToolRisk.Mutating;
        }
    }

    private sealed class UnknownRiskTool : StubTool
    {
        public UnknownRiskTool()
            : base("unknown")
        {
        }
    }

    /// <summary>
    /// 记录调用次数的最小工具实现。
    /// </summary>
    private class StubTool : ITool
    {
        private readonly string _name;

        public StubTool(string name)
        {
            _name = name;
        }

        public List<ToolCall> Calls { get; } = [];

        public string Name => _name;

        public string Description => "测试用工具。";

        /// <summary>
        /// 获取工具当前是否可用。
        /// </summary>
        public bool IsAvailable => true;

        public JsonElement ParametersSchema =>
            JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement.Clone();

        public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
        {
            Calls.Add(call);
            return Task.FromResult(ToolResult.Success(call.Id, "ok"));
        }
    }
}
