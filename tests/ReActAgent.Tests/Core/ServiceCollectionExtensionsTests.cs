using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;
using ReActAgent.Core.Soul;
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
            .AddLogging()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .AddSingleton<IToolRegistry>(ToolRegistryBuilder.Build(new RecordingTool()))
            .AddReActAgent()
            .BuildServiceProvider();

        // 智能体注册为请求作用域：在作用域内解析，根容器不持有作用域实例。
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetService<IAgent>().Should().NotBeNull();
        provider.GetService<IReasoningStrategyFactory>().Should().NotBeNull();
        provider.GetServices<IReasoningStrategy>().Should().HaveCount(2);
        provider.GetService<ITerminationStrategy>().Should().NotBeNull();
        provider.GetService<IRetryPolicy>().Should().NotBeNull();
        provider.GetService<IPromptBuilder>().Should().NotBeNull();
        provider.GetService<ITraceSink>().Should().NotBeNull();
        scope.ServiceProvider.GetService<IToolExecutor>().Should().NotBeNull();
    }

    [Fact]
    public void AddReActAgent_未显式注册会话存储_默认解析出内存会话存储()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .Configure<SessionOptions>(options =>
            {
                options.MaxSessions = 2;
                options.MaxMessagesPerSession = 1;
                options.TimeToLive = TimeSpan.FromMinutes(5);
                options.Storage = SessionStorageMode.Memory;
            })
            .AddReActAgent()
            .BuildServiceProvider();

        using var scope = provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create();

        store.Should().BeOfType<InMemorySessionStore>();
    }

    [Fact]
    public void AddReActAgent_宿主自行注册会话存储_使用宿主的实现()
    {
        var hostStore = new HostSessionStore();

        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .Configure<SessionOptions>(options =>
            {
                options.MaxSessions = 2;
                options.MaxMessagesPerSession = 1;
                options.TimeToLive = TimeSpan.FromMinutes(5);
                options.Storage = SessionStorageMode.Memory;
            })
            .AddSingleton<ISessionStore>(hostStore)
            .AddReActAgent()
            .BuildServiceProvider();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create()
            .Should().BeSameAs(hostStore);
    }

    [Fact]
    public void AddReActAgent_调用两次_会话存储候选不重复()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .AddReActAgent()
            .AddReActAgent()
            .BuildServiceProvider();

        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetServices<ISessionStore>().Should().HaveCount(2);
    }

    [Fact]
    public void AddReActAgent_未注册模型_解析会话存储失败()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddReActAgent()
            .BuildServiceProvider();

        using var scope = provider.CreateScope();

        // 会话存储构造依赖摘要器，摘要器又依赖模型；模型未登记时解析失败。
        var act = () => scope.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create();

        act.Should().Throw<InvalidOperationException>().WithMessage("*IChatModel*");
    }

    [Fact]
    public void AddReActAgent_配置为文件存储_按存储方式挑出文件实现()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .AddReActAgent()
            .Configure<SessionOptions>(options =>
            {
                options.Storage = SessionStorageMode.FileSystem;
                options.StoragePath = "./.sessions-test";
            })
            .BuildServiceProvider();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create()
            .Should().BeOfType<FileSystemSessionStore>();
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
            .AddLogging()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .AddReActAgent()
            .Configure<SessionOptions>(options =>
            {
                options.MaxSessions = 2;
                options.MaxMessagesPerSession = 1;
                options.TimeToLive = TimeSpan.FromMinutes(5);
                options.Storage = SessionStorageMode.FileSystem;
            })
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<SessionOptions>>().Value;

        options.MaxSessions.Should().Be(2);
        options.MaxMessagesPerSession.Should().Be(1);
        options.TimeToLive.Should().Be(TimeSpan.FromMinutes(5));
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create()
            .Should().BeOfType<FileSystemSessionStore>();
    }

    [Fact]
    public async Task ResumeAsync_使用装配出的会话存储_第二次提问带上历史()
    {
        var model = new ScriptedChatModel()
            .EnqueueText("第一个回答")
            .EnqueueText("第二个回答");

        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IChatModel>(model)
            .Configure<SessionOptions>(options =>
            {
                options.MaxSessions = 2;
                options.MaxMessagesPerSession = 1;
                options.TimeToLive = TimeSpan.FromMinutes(5);
                options.Storage = SessionStorageMode.Memory;
            })
            .AddSingleton<IToolRegistry>(ToolRegistryBuilder.Build(new RecordingTool()))
            .AddReActAgent(options => options.Stream = false)
            .BuildServiceProvider();

        using var scope = provider.CreateScope();
        var agent = scope.ServiceProvider.GetRequiredService<IAgent>();

        await agent.ResumeAsync("session-1", "第一个问题");
        await agent.ResumeAsync("session-1", "第二个问题");

        model.Requests[1].Messages.Should().Contain(m => m.Role == ChatRole.User && m.Content == "第一个问题");
        model.Requests[1].Messages.Should().Contain(m => m.Role == ChatRole.Assistant && m.Content == "第一个回答");
    }

    [Fact]
    public void AddReActAgent_解析灵魂来源_默认返回内置人设()
    {
        using var provider = new ServiceCollection()
            .AddReActAgent()
            .BuildServiceProvider();

        var soul = provider.GetRequiredService<ISoulProvider>().Current();

        soul.Should().NotBeNull();
        soul!.Description.Should().Contain("你是「小艺」");
    }

    [Fact]
    public void AddReActAgent_灵魂关闭_返回null()
    {
        using var provider = new ServiceCollection()
            .AddReActAgent()
            .Configure<SoulOptions>(options => options.Enabled = false)
            .BuildServiceProvider();

        provider.GetRequiredService<ISoulProvider>().Current().Should().BeNull();
    }

    [Fact]
    public void AddReActAgent_宿主自行注册灵魂来源_使用宿主的实现()
    {
        var stub = new StubSoulProvider(new AgentSoul { Description = "宿主灵魂" });

        using var provider = new ServiceCollection()
            .AddSingleton<ISoulProvider>(stub)
            .AddReActAgent()
            .BuildServiceProvider();

        provider.GetRequiredService<ISoulProvider>().Current()!.Description.Should().Be("宿主灵魂");
    }

    [Fact]
    public async Task AddReActAgent_装配出的智能体_系统提示词含灵魂()
    {
        var model = new ScriptedChatModel().EnqueueText("回答");

        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IChatModel>(model)
            .AddSingleton<IToolRegistry>(ToolRegistryBuilder.Build(new RecordingTool()))
            .AddReActAgent(options => options.Stream = false)
            .BuildServiceProvider();

        using var scope = provider.CreateScope();
        var agent = scope.ServiceProvider.GetRequiredService<IAgent>();

        await agent.RunAsync("问题");

        var system = model.Requests[0].Messages.First(m => m.Role == ChatRole.System);

        system.Content.Should().StartWith("你是「小艺」");
    }

    [Fact]
    public void AddReActAgent_同一作用域内解析智能体_返回同一实例()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .AddSingleton<IToolRegistry>(ToolRegistryBuilder.Build(new RecordingTool()))
            .AddReActAgent()
            .BuildServiceProvider();

        using var scope = provider.CreateScope();

        var first = scope.ServiceProvider.GetRequiredService<IAgent>();
        var second = scope.ServiceProvider.GetRequiredService<IAgent>();

        first.Should().BeSameAs(second);
    }

    [Fact]
    public void AddReActAgent_不同作用域解析智能体_返回不同实例()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .AddSingleton<IToolRegistry>(ToolRegistryBuilder.Build(new RecordingTool()))
            .AddReActAgent()
            .BuildServiceProvider();

        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();

        var first = firstScope.ServiceProvider.GetRequiredService<IAgent>();
        var second = secondScope.ServiceProvider.GetRequiredService<IAgent>();

        first.Should().NotBeSameAs(second);
    }

    /// <summary>
    /// 固定内容的灵魂来源替身。
    /// </summary>
    private sealed class StubSoulProvider : ISoulProvider
    {
        private readonly AgentSoul? _soul;

        public StubSoulProvider(AgentSoul? soul)
        {
            _soul = soul;
        }

        public AgentSoul? Current()
        {
            return _soul;
        }
    }

    /// <summary>
    /// 宿主登记的会话存储替身；工厂只读取存储方式。
    /// </summary>
    private sealed class HostSessionStore : ISessionStore
    {
        public SessionStorageMode Mode => SessionStorageMode.Memory;

        public Task<AgentSession> GetOrCreateAsync(string sessionId, CancellationToken ct = default)
        {
            throw new NotSupportedException();
        }

        public Task SaveAsync(AgentSession session, CancellationToken ct = default)
        {
            throw new NotSupportedException();
        }

        public Task<AgentSession> UpdateAsync(
            string sessionId,
            Func<AgentSession, AgentSession> updater,
            CancellationToken ct = default)
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyList<string>> ListSessionIdsAsync(CancellationToken ct = default)
        {
            throw new NotSupportedException();
        }

        public Task<bool> RemoveAsync(string sessionId, CancellationToken ct = default)
        {
            throw new NotSupportedException();
        }
    }
}
