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

}
