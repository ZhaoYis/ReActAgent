using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Core.Resilience;

namespace ReActAgent.Tests.Core;

public sealed class RetryPolicyTests
{
    [Fact]
    public async Task ExecuteAsync_首次成功_不重试()
    {
        var policy = new ExponentialBackoffRetryPolicy(3, TimeSpan.Zero);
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
        var policy = new ExponentialBackoffRetryPolicy(3, TimeSpan.Zero);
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
        var policy = new ExponentialBackoffRetryPolicy(3, TimeSpan.Zero);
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
        var policy = new ExponentialBackoffRetryPolicy(2, TimeSpan.Zero);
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
        var policy = new ExponentialBackoffRetryPolicy(3, TimeSpan.Zero);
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
}
