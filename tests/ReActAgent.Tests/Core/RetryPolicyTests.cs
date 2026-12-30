using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Resilience;

namespace ReActAgent.Tests.Core;

public sealed class RetryPolicyTests
{
    [Fact]
    public async Task ExecuteAsync_首次成功_不重试()
    {
        var policy = new ExponentialBackoffRetryPolicy(Options.Create(new AgentOptions { MaxModelRetries = 3, RetryBaseDelay = TimeSpan.Zero }));
        var attempts = 0;

        var result = await policy.ExecuteAsync(_ =>
        {
            attempts++;
            return Task.FromResult(42);
        });

        result.Should().Be(42);
        attempts.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_限流错误_重试后成功()
    {
        var policy = new ExponentialBackoffRetryPolicy(Options.Create(new AgentOptions { MaxModelRetries = 3, RetryBaseDelay = TimeSpan.Zero }));
        var attempts = 0;

        var result = await policy.ExecuteAsync<int>(_ =>
        {
            attempts++;
            if (attempts < 3)
            {
                throw new ModelInvocationException("限流") { StatusCode = 429 };
            }

            return Task.FromResult(7);
        });

        result.Should().Be(7);
        attempts.Should().Be(3);
    }

    [Fact]
    public async Task ExecuteAsync_鉴权错误_不重试直接抛出()
    {
        var policy = new ExponentialBackoffRetryPolicy(Options.Create(new AgentOptions { MaxModelRetries = 3, RetryBaseDelay = TimeSpan.Zero }));
        var attempts = 0;

        var act = async () => await policy.ExecuteAsync<int>(_ =>
        {
            attempts++;
            throw new ModelInvocationException("鉴权失败") { StatusCode = 401 };
        });

        await act.Should().ThrowAsync<ModelInvocationException>();
        attempts.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_超过最大重试次数_抛出最后一次异常()
    {
        var policy = new ExponentialBackoffRetryPolicy(Options.Create(new AgentOptions { MaxModelRetries = 2, RetryBaseDelay = TimeSpan.Zero }));
        var attempts = 0;

        var act = async () => await policy.ExecuteAsync<int>(_ =>
        {
            attempts++;
            throw new ModelInvocationException("服务端错误") { StatusCode = 500 };
        });

        await act.Should().ThrowAsync<ModelInvocationException>();
        attempts.Should().Be(3);
    }

    [Fact]
    public async Task ExecuteAsync_自定义判定返回false_不重试()
    {
        var policy = new ExponentialBackoffRetryPolicy(Options.Create(new AgentOptions { MaxModelRetries = 3, RetryBaseDelay = TimeSpan.Zero }));
        var attempts = 0;

        var act = async () => await policy.ExecuteAsync<int>(
            _ =>
            {
                attempts++;
                throw new ModelInvocationException("限流") { StatusCode = 429 };
            },
            _ => false);

        await act.Should().ThrowAsync<ModelInvocationException>();
        attempts.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_发生重试_轨迹记录重试事件()
    {
        var sink = new MemoryTraceSink();
        var policy = new ExponentialBackoffRetryPolicy(
            Options.Create(new AgentOptions { MaxModelRetries = 3, RetryBaseDelay = TimeSpan.Zero }), trace: sink);
        var attempts = 0;

        await policy.ExecuteAsync<int>(_ =>
        {
            attempts++;
            if (attempts < 2)
            {
                throw new ModelInvocationException("限流") { StatusCode = 429 };
            }

            return Task.FromResult(1);
        });

        var retry = sink.Events.Should().ContainSingle(e => e.Type == TraceEventType.ModelRetry).Subject;
        retry.ErrorName.Should().Be(ModelErrorNames.RateLimited);
        retry.Attempt.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_未发生重试_轨迹无重试事件()
    {
        var sink = new MemoryTraceSink();
        var policy = new ExponentialBackoffRetryPolicy(
            Options.Create(new AgentOptions { MaxModelRetries = 3, RetryBaseDelay = TimeSpan.Zero }), trace: sink);

        await policy.ExecuteAsync(_ => Task.FromResult(1));

        sink.Events.Should().NotContain(e => e.Type == TraceEventType.ModelRetry);
    }

    [Fact]
    public void Classify_按状态码归类失败身份()
    {
        ModelErrorNames.Classify(new ModelInvocationException("x") { StatusCode = 429 })
            .Should().Be(ModelErrorNames.RateLimited);
        ModelErrorNames.Classify(new ModelInvocationException("x") { StatusCode = 401 })
            .Should().Be(ModelErrorNames.Unauthorized);
        ModelErrorNames.Classify(new ModelInvocationException("x") { StatusCode = 404 })
            .Should().Be(ModelErrorNames.NotFound);
        ModelErrorNames.Classify(new ModelInvocationException("x") { StatusCode = 503 })
            .Should().Be(ModelErrorNames.ServerError);
        ModelErrorNames.Classify(new ModelInvocationException("x"))
            .Should().Be(ModelErrorNames.Network);
        ModelErrorNames.Classify(new ProtocolException("x"))
            .Should().Be(ModelErrorNames.Protocol);
        ModelErrorNames.Classify(new InvalidOperationException("x"))
            .Should().Be(ModelErrorNames.Unknown);
    }
}
