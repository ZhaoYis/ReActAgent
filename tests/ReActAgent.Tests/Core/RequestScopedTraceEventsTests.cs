using Microsoft.Extensions.DependencyInjection;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Sessions;
using ReActAgent.Tests.Fakes;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 校验由单例协作者产生的事件能进入本次请求的轨迹出口。
/// </summary>
/// <remarks>
/// 重试与会话摘要原先由单例协作者写入全局轨迹，请求级出口（如 SSE）看不到。
/// 修复后这两类事件写入请求级出口，由它转发到全局轨迹。
/// </remarks>
public sealed class RequestScopedTraceEventsTests
{
    [Fact]
    public async Task 重试事实_写入请求级出口_挂载的目标能收到事件()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IChatModel>(new ScriptedChatModel());
        services.AddReActAgent(options =>
        {
            options.MaxModelRetries = 1;
            options.RetryBaseDelay = TimeSpan.Zero;
        });

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var attached = new MemoryTraceSink();
        scope.ServiceProvider.GetRequiredService<IRequestTraceSink>().Attach(attached);

        var policy = scope.ServiceProvider.GetRequiredService<IRetryPolicy>();

        var attempts = 0;

        var result = await policy.ExecuteAsync<int>(_ =>
        {
            attempts++;

            if (attempts == 1)
            {
                throw new ModelInvocationException("限流。") { StatusCode = 429 };
            }

            return Task.FromResult(7);
        });

        result.Should().Be(7);
        attached.Events.Should().Contain(traceEvent => traceEvent.Type == TraceEventType.ModelRetry);
    }

    [Fact]
    public async Task 会话摘要_写入请求级出口_挂载的目标能收到事件()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("这是摘要。");

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IChatModel>(model);
        services.Configure<SessionOptions>(options =>
        {
            options.Storage = SessionStorageMode.Memory;
            options.SummarizeAfterMessages = 2;
            options.KeepRecentMessages = 1;
        });
        services.AddReActAgent();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var attached = new MemoryTraceSink();
        scope.ServiceProvider.GetRequiredService<IRequestTraceSink>().Attach(attached);

        var store = scope.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create();

        await store.SaveAsync(new AgentSession
        {
            SessionId = "session-1",
            Messages =
            [
                ChatMessage.User("第一个问题。"),
                ChatMessage.Assistant("第一个回答。"),
                ChatMessage.User("第二个问题。"),
            ],
        });

        attached.Events.Should().Contain(traceEvent => traceEvent.Type == TraceEventType.SessionSummary);
    }

    [Fact]
    public async Task 会话存储_跨请求作用域_会话内容仍然保留()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IChatModel>(new ScriptedChatModel());
        services.AddReActAgent();

        using var provider = services.BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        await first.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create().SaveAsync(new AgentSession
        {
            SessionId = "session-1",
            Messages = [ChatMessage.User("记住我。")],
        });

        var session = await second.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create()
            .GetOrCreateAsync("session-1");

        session.Messages.Should().ContainSingle(message => message.Content.Contains("记住我。"));
    }

    [Fact]
    public void 会话存储_每个请求各自持有存储实例()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IChatModel>(new ScriptedChatModel());
        services.Configure<SessionOptions>(options => options.SummarizeAfterMessages = 2);
        services.AddReActAgent();

        using var provider = services.BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        var store = first.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create();
        var other = second.ServiceProvider.GetRequiredService<ISessionStoreFactory>().Create();

        // 存储实例是请求作用域对象：它绑定本次请求的轨迹出口。
        store.Should().BeOfType<InMemorySessionStore>();
        store.Should().NotBeSameAs(other);
    }
}
