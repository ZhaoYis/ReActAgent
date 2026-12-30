namespace ReActAgent.Tests.Core;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Abstractions;
using Abstractions.Models;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Sessions;
using Fakes;

/// <summary>
/// 验证工具执行器从容器解析时的协作者装配。
/// </summary>
/// <remarks>
/// 智能体依赖容器里的执行器装配。任何一处漏装配协作者，
/// 宿主钩子、审批策略与会话授权就会静默失效。
/// </remarks>
public sealed class ToolExecutorCompositionTests
{
    [Fact]
    public async Task Resolve_宿主钩子否决工具调用_调用被拒绝()
    {
        var tool = new MutatingStubTool();
        var provider = BuildProvider(ToolRegistryBuilder.Build(tool), new DenyingHooks());

        // 执行器是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<IToolExecutor>();

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" }
        ]);

        results[0].IsError.Should().BeTrue();
        results[0].Content.Should().Contain("钩子");
        tool.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Resolve_审批策略要求确认_没有确认器时调用被拒绝()
    {
        var tool = new MutatingStubTool();
        var provider = BuildProvider(
            ToolRegistryBuilder.Build(tool),
            approval: new ToolApprovalOptions { RequireApproval = true });

        // 容器里没有可放行的确认器，默认实现一律拒绝。
        // 执行器是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<IToolExecutor>();

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" }
        ]);

        results[0].IsError.Should().BeTrue();
        tool.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Resolve_审批策略关闭_有副作用的工具直接放行()
    {
        // 审批策略取自容器：配置关掉审批时，执行器必须读到关闭后的值，
        // 而不是回落到默认的"需要确认"。
        var tool = new MutatingStubTool();
        var provider = BuildProvider(
            ToolRegistryBuilder.Build(tool),
            approval: new ToolApprovalOptions { RequireApproval = false });

        // 执行器是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<IToolExecutor>();

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" }
        ]);

        results[0].IsError.Should().BeFalse();
        tool.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task Resolve_会话已授权_有副作用的工具跳过确认()
    {
        var grants = new SessionMetadataGrantStore(new SessionStoreFactory(
            [new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null)],
            Options.Create(new SessionOptions())));
        await grants.GrantAsync("s1", "mutating");

        var tool = new MutatingStubTool();
        var provider = BuildProvider(
            ToolRegistryBuilder.Build(tool),
            grants: grants,
            approval: new ToolApprovalOptions { RequireApproval = true });

        // 执行器是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<IToolExecutor>();

        var results = await executor.ExecuteAsync(
            [
                new ToolCall { Id = "c1", FunctionName = "mutating", ArgumentsJson = "{}" }
            ],
            "s1");

        results[0].IsError.Should().BeFalse();
        tool.Calls.Should().HaveCount(1);
    }

    /// <summary>
    /// 构造一个带齐各项协作方的服务提供者。
    /// </summary>
    /// <param name="registry">被测执行器使用的工具注册表。</param>
    /// <param name="hooks">可选的宿主钩子。</param>
    /// <param name="grants">可选的会话授权记录。</param>
    /// <param name="approval">可选的审批策略；为 <see langword="null"/> 时用默认值。</param>
    /// <returns>服务提供者。</returns>
    private static ServiceProvider BuildProvider(
        IToolRegistry registry,
        IAgentHooks? hooks = null,
        IToolGrantStore? grants = null,
        ToolApprovalOptions? approval = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IChatModel>(new ScriptedChatModel());
        services.AddReActAgent();

        services.Replace(ServiceDescriptor.Singleton(registry));

        if (hooks is not null)
        {
            services.Replace(ServiceDescriptor.Singleton<IAgentHooks>(hooks));
        }

        if (grants is not null)
        {
            services.Replace(ServiceDescriptor.Singleton<IToolGrantStore>(grants));
        }

        if (approval is not null)
        {
            services.Configure<ToolApprovalOptions>(options =>
            {
                options.RequireApproval = approval.RequireApproval;
                options.ApprovalTimeout = approval.ApprovalTimeout;
            });
        }

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// 一律否决工具调用的宿主钩子。
    /// </summary>
    private sealed class DenyingHooks : IAgentHooks
    {
        /// <inheritdoc/>
        public Task<bool> OnBeforeToolCallAsync(ToolCall call, CancellationToken ct = default)
        {
            return Task.FromResult(false);
        }

        /// <inheritdoc/>
        public Task OnAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task OnReasoningCompletedAsync(
            string thought,
            IReadOnlyList<ToolCall> toolCalls,
            CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task OnBeforeTerminationAsync(string reason, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task OnFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task<string?> OnRewriteFinalAnswerAsync(string answer, CancellationToken ct = default)
        {
            return Task.FromResult<string?>(answer);
        }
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

        /// <summary>
        /// 获取工具当前是否可用。
        /// </summary>
        public bool IsAvailable => true;

        /// <inheritdoc/>
        public System.Text.Json.JsonElement ParametersSchema =>
            System.Text.Json.JsonDocument.Parse("""{"type":"object"}""").RootElement.Clone();

        /// <inheritdoc/>
        public ToolRisk GetRisk(ToolCall call)
        {
            return ToolRisk.Mutating;
        }

        /// <inheritdoc/>
        public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
        {
            Calls.Add(call);
            return Task.FromResult(ToolResult.Success(call.Id, "ok"));
        }
    }
}
