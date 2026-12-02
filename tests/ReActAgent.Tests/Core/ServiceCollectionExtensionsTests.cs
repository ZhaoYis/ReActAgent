using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Termination;
using ReActAgent.Tools;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证依赖注入装配的结果。
/// </summary>
public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddReActAgent_解析智能体_全部协作者均可解析()
    {
        using var provider = new ServiceCollection()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .AddSingleton<IToolRegistry>(ToolRegistryBuilder.Build(new RecordingTool()))
            .AddReActAgent()
            .BuildServiceProvider();

        provider.GetService<IAgent>().Should().NotBeNull();
        provider.GetService<IReasoningStrategy>().Should().NotBeNull();
        provider.GetService<ITerminationStrategy>().Should().NotBeNull();
        provider.GetService<IRetryPolicy>().Should().NotBeNull();
        provider.GetService<IPromptBuilder>().Should().NotBeNull();
        provider.GetService<ITraceSink>().Should().NotBeNull();
        provider.GetService<ToolExecutor>().Should().NotBeNull();
    }

    [Fact]
    public void AddReActAgent_未显式注册会话存储_默认解析出内存会话存储()
    {
        using var provider = new ServiceCollection()
            .AddReActAgent()
            .BuildServiceProvider();

        var store = provider.GetService<ISessionStore>();

        store.Should().NotBeNull();
        store.Should().BeOfType<InMemorySessionStore>();
    }

    [Fact]
    public void AddReActAgent_宿主自行注册会话存储_使用宿主的实现()
    {
        using var provider = new ServiceCollection()
            .AddSingleton<ISessionStore, InMemorySessionStore>()
            .AddReActAgent()
            .BuildServiceProvider();

        provider.GetRequiredService<ISessionStore>().Should().BeOfType<InMemorySessionStore>();
    }

    [Fact]
    public void AddReActAgent_宿主用Configure覆盖会话容量_选项按配置生效()
    {
        using var provider = new ServiceCollection()
            .AddReActAgent()
            .Configure<SessionOptions>(options => options.MaxSessions = 7)
            .BuildServiceProvider();

        provider.GetRequiredService<IOptions<SessionOptions>>().Value.MaxSessions.Should().Be(7);
    }

    [Fact]
    public void AddReActAgent_宿主用Configure覆盖审批开关_选项按配置生效()
    {
        using var provider = new ServiceCollection()
            .AddReActAgent()
            .Configure<ToolApprovalOptions>(options => options.RequireApproval = false)
            .BuildServiceProvider();

        provider.GetRequiredService<IOptions<ToolApprovalOptions>>().Value.RequireApproval.Should().BeFalse();
    }

    [Fact]
    public void AddReActAgent_未覆盖时审批默认开启()
    {
        using var provider = new ServiceCollection()
            .AddReActAgent()
            .BuildServiceProvider();

        provider.GetRequiredService<IOptions<ToolApprovalOptions>>().Value.RequireApproval.Should().BeTrue();
    }

    [Fact]
    public void AddReActAgent_配置会话容量_选项按配置生效()
    {
        using var provider = new ServiceCollection()
            .AddReActAgent()
            .Configure<SessionOptions>(options =>
            {
                options.MaxSessions = 2;
                options.MaxMessagesPerSession = 1;
                options.TimeToLive = TimeSpan.FromMinutes(5);
            })
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<SessionOptions>>().Value;

        options.MaxSessions.Should().Be(2);
        options.MaxMessagesPerSession.Should().Be(1);
        options.TimeToLive.Should().Be(TimeSpan.FromMinutes(5));
        provider.GetRequiredService<ISessionStore>().Should().BeOfType<InMemorySessionStore>();
    }

    [Fact]
    public async Task ResumeAsync_使用装配出的会话存储_第二次提问带上历史()
    {
        var model = new ScriptedChatModel()
            .EnqueueText("第一个回答")
            .EnqueueText("第二个回答");

        using var provider = new ServiceCollection()
            .AddSingleton<IChatModel>(model)
            .AddSingleton<IToolRegistry>(ToolRegistryBuilder.Build(new RecordingTool()))
            .AddReActAgent(options => options.Stream = false)
            .BuildServiceProvider();

        var agent = provider.GetRequiredService<IAgent>();

        await agent.ResumeAsync("session-1", "第一个问题");
        await agent.ResumeAsync("session-1", "第二个问题");

        model.Requests[1].Messages.Should().Contain(m => m.Role == ChatRole.User && m.Content == "第一个问题");
        model.Requests[1].Messages.Should().Contain(m => m.Role == ChatRole.Assistant && m.Content == "第一个回答");
    }
}
