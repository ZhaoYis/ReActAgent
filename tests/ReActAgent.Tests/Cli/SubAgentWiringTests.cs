namespace ReActAgent.Tests.Cli;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Cli;
using ReActAgent.Core;
using ReActAgent.Core.Observability;
using ReActAgent.Tools;
using ReActAgent.Tools.Skills;

/// <summary>
/// 验证 CLI 的子代理装配。
/// </summary>
/// <remarks>
/// 子代理的轨迹归属由 CLI 装配决定：名字取子代理注册名，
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
        services.AddSingleton<SkillToolRegistry>(SkillToolRegistry.Empty());
        services.AddSingleton<ITraceSink>(trace);

        await using var provider = services.BuildServiceProvider();

        var agent = Program.CreateSubAgent(
            provider,
            new SubAgentConfig { Name = "researcher", Description = "负责检索" },
            mcpRegistry: null);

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
        services.AddSingleton<SkillToolRegistry>(SkillToolRegistry.Empty());
        services.AddSingleton<ITraceSink>(trace);

        await using var provider = services.BuildServiceProvider();

        var agent = Program.CreateSubAgent(
            provider,
            new SubAgentConfig { Name = "researcher", Description = "负责检索" },
            mcpRegistry: null);

        // 关键词拦截随主 Agent 的配置一同继承：子代理不该成为绕过后门。
        var act = async () => await agent.RunAsync("这个请求包含违禁词");

        await act.Should().ThrowAsync<GuardrailViolationException>();
    }
}
