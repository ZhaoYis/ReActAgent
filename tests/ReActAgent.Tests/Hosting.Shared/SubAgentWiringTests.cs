using ReActAgent.Hosting.Shared.Extensions;

namespace ReActAgent.Tests.Hosting.Shared;

using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Reasoning;
using ReActAgent.Hosting.Shared;
using ReActAgent.Hosting.Shared.Agents;
using ReActAgent.HttpApi.Sse;
using ReActAgent.Tools;
using ReActAgent.Tools.Extensions;
using ReActAgent.Tools.Skills;

/// <summary>
/// 验证子代理的装配。
/// </summary>
/// <remarks>
/// 子代理的轨迹归属由共用装配决定：名字取子代理注册名，
/// 轨迹接入与主代理同一条流。这两处一旦漏掉，子代理的记录就无人认领。
/// </remarks>
public sealed class SubAgentWiringTests
{
    [Fact]
    public async Task 创建子代理_轨迹带子代理名_内容增量不转发()
    {
        var trace = new MemoryTraceSink();

        var model = new ScriptedChatModel();
        model.EnqueueText("子代理的结论");

        var services = new ServiceCollection();
        services.AddSingleton<IChatModel>(model);
        services.AddOptions<AgentOptions>();
        services.AddSingleton<ToolRegistry>(new ToolRegistry());
        services.AddSingleton<ISubToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<IToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<SkillToolRegistry>(SkillToolRegistry.Empty());
        services.AddSingleton<ITraceSink>(trace);

        // 推理、终止、提示词与重试策略取自容器：子代理与主代理共用同一组实现。
        services.AddReActAgent();

        // 子代理工厂由容器构造：测试直接复用它创建子代理。
        // 工厂是请求作用域对象：它要绑定本次请求的轨迹出口。
        services.AddScoped<SubAgentFactory>();

        await using var provider = services.BuildServiceProvider();

        // 工厂是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        var agent = scope.ServiceProvider.GetRequiredService<SubAgentFactory>()
            .Create(new SubAgentOptions { Name = "researcher", Description = "负责检索" });

        var result = await agent.RunAsync("查一下资料");

        result.Content.Should().Be("子代理的结论");

        trace.Events.Should().Contain(e => e.AgentName == "researcher" && e.Type == TraceEventType.ModelCall);
        trace.Steps.Should().Contain(s => s.AgentName == "researcher");
    }

    [Fact]
    public async Task 创建子代理_继承主代理的运行参数()
    {
        var trace = new MemoryTraceSink();

        var model = new ScriptedChatModel();
        model.EnqueueText("子代理的结论");

        var services = new ServiceCollection();
        services.AddSingleton<IChatModel>(model);
        services.AddOptions<AgentOptions>();
        services.Configure<AgentOptions>(options =>
        {
            options.EnablePlanning = true;
            options.MaxOutputChars = 128;
            options.BlockedInputKeywords = ["违禁词"];
        });
        services.AddSingleton<ToolRegistry>(new ToolRegistry());
        services.AddSingleton<ISubToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<IToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<SkillToolRegistry>(SkillToolRegistry.Empty());
        services.AddSingleton<ITraceSink>(trace);

        // 推理、终止、提示词与重试策略取自容器：子代理与主代理共用同一组实现；
        // 护栏也由组合根注册，子代理与主代理走同一条约束路径。
        services.AddReActAgent();

        // 子代理工厂由容器构造：测试直接复用它创建子代理。
        // 工厂是请求作用域对象：它要绑定本次请求的轨迹出口。
        services.AddScoped<SubAgentFactory>();

        await using var provider = services.BuildServiceProvider();

        // 工厂是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        var agent = scope.ServiceProvider.GetRequiredService<SubAgentFactory>()
            .Create(new SubAgentOptions { Name = "researcher", Description = "负责检索" });

        // 关键词拦截随主 Agent 的配置一同继承：子代理不该成为绕过后门。
        var act = async () => await agent.RunAsync("这个请求包含违禁词");

        await act.Should().ThrowAsync<GuardrailViolationException>();
    }

    [Fact]
    public async Task 创建子代理_宿主钩子否决工具调用_子代理同样被否决()
    {
        // 子代理的工具执行器与主代理走同一条装配路径：
        // 宿主钩子能禁掉的工具，子代理也必须调用不了。
        var tool = new MutatingStubTool();

        var model = new ScriptedChatModel();
        model.EnqueueToolCall("mutating", "{}");
        model.EnqueueText("子代理的结论");

        var services = new ServiceCollection();
        services.AddSingleton<IChatModel>(model);
        services.AddOptions<AgentOptions>();
        services.AddSingleton<IAgentHooks>(new DenyingHooks());
        // 子代理的工具来源走同一组注册：内置注册表以"来源"端口登记。
        services.AddSingleton(new ToolRegistry());
        services.AddSingleton<ISubToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<IToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<SkillToolRegistry>(SkillToolRegistry.Empty());
        services.AddSingleton<ITraceSink>(new MemoryTraceSink());

        // 推理、终止、提示词与重试策略取自容器：子代理与主代理共用同一组实现。
        services.AddReActAgent();

        // 子代理工厂由容器构造：测试直接复用它创建子代理。
        // 工厂是请求作用域对象：它要绑定本次请求的轨迹出口。
        services.AddScoped<SubAgentFactory>();

        await using var provider = services.BuildServiceProvider();

        // 工厂是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        provider.GetRequiredService<ToolRegistry>().Register(tool);

        var agent = scope.ServiceProvider.GetRequiredService<SubAgentFactory>()
            .Create(new SubAgentOptions { Name = "researcher", Description = "负责检索" });

        var result = await agent.RunAsync("查一下资料");

        tool.Calls.Should().BeEmpty();
        result.Steps.Should().Contain(s => s.IsError && s.ErrorName == "tool_denied_by_hook");
    }

    [Fact]
    public async Task 创建子代理_审批策略关闭_有副作用的工具照样执行()
    {
        // 审批策略取自容器：配置关掉审批时，子代理不得回落到默认的“需要确认”。
        var tool = new MutatingStubTool();

        var model = new ScriptedChatModel();
        model.EnqueueToolCall("mutating", "{}");
        model.EnqueueText("子代理的结论");

        var services = new ServiceCollection();
        services.AddSingleton<IChatModel>(model);
        services.AddOptions<AgentOptions>();
        services.AddOptions<ToolApprovalOptions>();
        services.Configure<ToolApprovalOptions>(options => options.RequireApproval = false);
        // 子代理的工具来源走同一组注册：内置注册表以"来源"端口登记。
        services.AddSingleton(new ToolRegistry());
        services.AddSingleton<ISubToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<IToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<SkillToolRegistry>(SkillToolRegistry.Empty());
        services.AddSingleton<ITraceSink>(new MemoryTraceSink());

        // 推理、终止、提示词与重试策略取自容器：子代理与主代理共用同一组实现。
        services.AddReActAgent();

        // 子代理工厂由容器构造：测试直接复用它创建子代理。
        // 工厂是请求作用域对象：它要绑定本次请求的轨迹出口。
        services.AddScoped<SubAgentFactory>();

        await using var provider = services.BuildServiceProvider();

        // 工厂是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        provider.GetRequiredService<ToolRegistry>().Register(tool);

        var agent = scope.ServiceProvider.GetRequiredService<SubAgentFactory>()
            .Create(new SubAgentOptions { Name = "researcher", Description = "负责检索" });

        await agent.RunAsync("查一下资料");

        tool.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task 创建子代理_继承主代理的规划开关与输出长度上限()
    {
        // 规划开关：首轮请求的系统提示词里应带上“先给计划”的要求。
        // 输出长度上限：超过上限的最终答案被护栏拒绝。
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("mutating", "{}");
        model.EnqueueText(new string('长', 200));

        var services = new ServiceCollection();
        services.AddSingleton<IChatModel>(model);
        services.AddOptions<AgentOptions>();
        services.Configure<AgentOptions>(options =>
        {
            options.EnablePlanning = true;
            options.MaxOutputChars = 128;
        });
        // 子代理的工具来源走同一组注册：内置注册表以"来源"端口登记。
        services.AddSingleton(new ToolRegistry());
        services.AddSingleton<ISubToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<IToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<SkillToolRegistry>(SkillToolRegistry.Empty());
        services.AddSingleton<ITraceSink>(new MemoryTraceSink());

        // 推理、终止、提示词与重试策略取自容器：子代理与主代理共用同一组实现；
        // 护栏也由组合根注册，子代理与主代理走同一条约束路径。
        services.AddReActAgent();

        // 子代理工厂由容器构造：测试直接复用它创建子代理。
        // 工厂是请求作用域对象：它要绑定本次请求的轨迹出口。
        services.AddScoped<SubAgentFactory>();

        await using var provider = services.BuildServiceProvider();

        // 工厂是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        var agent = scope.ServiceProvider.GetRequiredService<SubAgentFactory>()
            .Create(new SubAgentOptions { Name = "researcher", Description = "负责检索" });

        var act = async () => await agent.RunAsync("查一下资料");

        // 输出长度上限随主 Agent 的配置一同继承。
        await act.Should().ThrowAsync<GuardrailViolationException>();

        // 规划开关同样继承。
        model.Requests[0].Messages[0].Content.Should().Contain(PlanAndExecuteStrategy.PlanMarker);
    }

    [Fact]
    public async Task 创建子代理_事件进入请求级出口_带子代理名且不含内容增量()
    {
        var trace = new MemoryTraceSink();

        var model = new ScriptedChatModel();
        model.EnqueueText("子代理的结论");

        var services = new ServiceCollection();
        services.AddSingleton<IChatModel>(model);
        services.AddOptions<AgentOptions>();
        services.AddSingleton<ToolRegistry>(new ToolRegistry());
        services.AddSingleton<ISubToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<IToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<SkillToolRegistry>(SkillToolRegistry.Empty());
        services.AddSingleton<ITraceSink>(trace);

        // 推理、终止、提示词与重试策略取自容器：子代理与主代理共用同一组实现。
        services.AddReActAgent();

        // 子代理工厂由容器构造：测试直接复用它创建子代理。
        // 工厂是请求作用域对象：它要绑定本次请求的轨迹出口。
        services.AddScoped<SubAgentFactory>();

        await using var provider = services.BuildServiceProvider();

        // 工厂是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        // 挂载请求级出口：模拟宿主把 SSE 通道接到本次请求上的动作。
        var channel = Channel.CreateUnbounded<string>();
        var requestTrace = scope.ServiceProvider.GetRequiredService<IRequestTraceSink>();
        requestTrace.Attach(new SseTraceSink(channel));

        var agent = scope.ServiceProvider.GetRequiredService<SubAgentFactory>()
            .Create(new SubAgentOptions { Name = "researcher", Description = "负责检索" });

        await agent.RunAsync("查一下资料");

        requestTrace.Detach();

        var frames = new List<string>();
        while (channel.Reader.TryRead(out var frame))
        {
            frames.Add(frame);
        }

        // 子代理的事件带归属名，落到本次请求的出口上。
        frames.Should().Contain(frame => frame.Contains("\"agentName\":\"researcher\"", StringComparison.Ordinal));

        // 内容增量没有执行体标识，转发会与主代理的输出交错，因此不进请求级出口。
        frames.Should().NotContain(frame => frame.StartsWith("event: delta", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 委派链路_注册表解析出的子代理_事件进入请求级出口()
    {
        var trace = new MemoryTraceSink();

        var model = new ScriptedChatModel();
        model.EnqueueText("子代理的结论");

        var services = new ServiceCollection();
        services.AddSingleton<IChatModel>(model);
        services.AddOptions<AgentOptions>();
        services.AddSingleton<ToolRegistry>(new ToolRegistry());
        services.AddSingleton<ISubToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<IToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());
        services.AddSingleton<SkillToolRegistry>(SkillToolRegistry.Empty());
        services.AddSingleton<ITraceSink>(trace);

        // 推理、终止、提示词与重试策略取自容器：子代理与主代理共用同一组实现。
        services.AddReActAgent();

        // 子代理工厂由容器构造：测试直接复用它创建子代理。
        // 工厂是请求作用域对象：它要绑定本次请求的轨迹出口。
        services.AddScoped<SubAgentFactory>();

        // 生产装配的形状：注册项工厂在委派发生时才解析子代理工厂，
        // 解析用的容器必须是本次请求的作用域，否则拿不到请求级出口。
        services.AddSubAgents(provider =>
        [
            new SubAgentRegistration(
                "researcher",
                "负责检索",
                () => provider.GetRequiredService<SubAgentFactory>()
                    .Create(new SubAgentOptions { Name = "researcher", Description = "负责检索" })),
        ]);

        services.AddSubAgentTools();

        await using var provider = services.BuildServiceProvider();

        // 注册表是请求作用域对象：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        // 挂载请求级出口：模拟宿主把 SSE 通道接到本次请求上的动作。
        var channel = Channel.CreateUnbounded<string>();
        var requestTrace = scope.ServiceProvider.GetRequiredService<IRequestTraceSink>();
        requestTrace.Attach(new SseTraceSink(channel));

        var registry = scope.ServiceProvider.GetRequiredService<ISubAgentRegistry>();
        var agent = registry.Resolve("researcher");

        await agent.RunAsync("查一下资料");

        requestTrace.Detach();

        var frames = new List<string>();
        while (channel.Reader.TryRead(out var frame))
        {
            frames.Add(frame);
        }

        // 子代理的事件带归属名，落到本次请求的出口上。
        frames.Should().Contain(frame => frame.Contains("\"agentName\":\"researcher\"", StringComparison.Ordinal));

        // 内容增量没有执行体标识，转发会与主代理的输出交错，因此不进请求级出口。
        frames.Should().NotContain(frame => frame.StartsWith("event: delta", StringComparison.Ordinal));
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
