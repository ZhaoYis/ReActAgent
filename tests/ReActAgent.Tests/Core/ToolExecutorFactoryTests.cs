namespace ReActAgent.Tests.Core;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Sessions;
using ReActAgent.Tests.Fakes;

/// <summary>
/// 验证工具执行器的共享装配路径。
/// </summary>
/// <remarks>
/// 主代理与子代理都从这条路径拿执行器。任何一处漏装配协作者，
/// 宿主钩子、审批策略与会话授权就会对那个执行体静默失效。
/// </remarks>
public sealed class ToolExecutorFactoryTests
{
    [Fact]
    public async Task Create_宿主钩子否决工具调用_调用被拒绝()
    {
        var provider = BuildProvider(hooks: new DenyingHooks());
        var tool = new MutatingStubTool();

        var executor = ToolExecutorFactory.Create(
            provider,
            ToolRegistryBuilder.Build(tool),
            new ToolExecutionOptions());

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" },
        ]);

        results[0].IsError.Should().BeTrue();
        results[0].Content.Should().Contain("钩子");
        tool.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_审批策略要求确认_没有确认器时调用被拒绝()
    {
        var provider = BuildProvider(approval: new ToolApprovalOptions { RequireApproval = true });
        var tool = new MutatingStubTool();

        var executor = ToolExecutorFactory.Create(
            provider,
            ToolRegistryBuilder.Build(tool),
            new ToolExecutionOptions());

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" },
        ]);

        results[0].IsError.Should().BeTrue();
        tool.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_审批策略关闭_有副作用的工具直接放行()
    {
        // 审批策略取自容器：配置关掉审批时，执行器必须读到关闭后的值，
        // 而不是回落到默认的"需要确认"。
        var provider = BuildProvider(approval: new ToolApprovalOptions { RequireApproval = false });
        var tool = new MutatingStubTool();

        var executor = ToolExecutorFactory.Create(
            provider,
            ToolRegistryBuilder.Build(tool),
            new ToolExecutionOptions());

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" },
        ]);

        results[0].IsError.Should().BeFalse();
        tool.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task Create_会话已授权_有副作用的工具跳过确认()
    {
        var grants = new SessionMetadataGrantStore(new InMemorySessionStore());
        await grants.GrantAsync("s1", "mutating");

        var provider = BuildProvider(grants: grants);
        var tool = new MutatingStubTool();

        var executor = ToolExecutorFactory.Create(
            provider,
            ToolRegistryBuilder.Build(tool),
            new ToolExecutionOptions());

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" },
        ],
            "s1");

        results[0].IsError.Should().BeFalse();
        tool.Calls.Should().HaveCount(1);
    }

    /// <summary>
    /// 构造一个带齐各项协作方的服务提供者。
    /// </summary>
    /// <param name="hooks">可选的宿主钩子。</param>
    /// <param name="grants">可选的会话授权记录。</param>
    /// <param name="approval">可选的审批策略；为 <see langword="null"/> 时用默认值。</param>
    /// <returns>服务提供者。</returns>
    private static ServiceProvider BuildProvider(
        IAgentHooks? hooks = null,
        IToolGrantStore? grants = null,
        ToolApprovalOptions? approval = null)
    {
        var services = new ServiceCollection();
        services.AddOptions<AgentHooksOptions>();
        services.Configure<AgentHooksOptions>(_ => { });

        if (hooks is not null)
        {
            services.AddSingleton(hooks);
        }

        if (grants is not null)
        {
            services.AddSingleton(grants);
        }

        var approvalOptions = approval ?? new ToolApprovalOptions();
        services.AddOptions<ToolApprovalOptions>();
        services.Configure<ToolApprovalOptions>(options =>
        {
            options.RequireApproval = approvalOptions.RequireApproval;
            options.ApprovalTimeout = approvalOptions.ApprovalTimeout;
        });

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// 一律否决工具调用的宿主钩子。
    /// </summary>
    private sealed class DenyingHooks : IAgentHooks
    {
        /// <inheritdoc/>
        public Task<bool> OnBeforeToolCallAsync(ToolCall call, CancellationToken ct = default) =>
            Task.FromResult(false);

        /// <inheritdoc/>
        public Task OnAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct = default) =>
            Task.CompletedTask;

        /// <inheritdoc/>
        public Task OnReasoningCompletedAsync(
            string thought,
            IReadOnlyList<ToolCall> toolCalls,
            CancellationToken ct = default) => Task.CompletedTask;

        /// <inheritdoc/>
        public Task OnBeforeTerminationAsync(string reason, CancellationToken ct = default) =>
            Task.CompletedTask;

        /// <inheritdoc/>
        public Task OnFinalAnswerAsync(string answer, CancellationToken ct = default) =>
            Task.CompletedTask;

        /// <inheritdoc/>
        public Task<string?> OnRewriteFinalAnswerAsync(string answer, CancellationToken ct = default) =>
            Task.FromResult<string?>(answer);
    }

    /// <summary>
    /// 会改变外部状态、因而需要确认的工具。
    /// </summary>
    private sealed class MutatingStubTool : ITool, IToolRiskMetadata
    {
        /// <summary>
        /// 获取已收到的调用请求。
        /// </summary>
        public List<ToolCall> Calls { get; } = [];

        /// <inheritdoc/>
        public string Name => "mutating";

        /// <inheritdoc/>
        public string Description => "测试用：会改变外部状态的工具。";

        /// <inheritdoc/>
        public System.Text.Json.JsonElement ParametersSchema =>
            System.Text.Json.JsonDocument.Parse("""{"type":"object"}""").RootElement.Clone();

        /// <inheritdoc/>
        public ToolRisk GetRisk(ToolCall call) => ToolRisk.Mutating;

        /// <inheritdoc/>
        public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
        {
            Calls.Add(call);
            return Task.FromResult(ToolResult.Success(call.Id, "ok"));
        }
    }
}
