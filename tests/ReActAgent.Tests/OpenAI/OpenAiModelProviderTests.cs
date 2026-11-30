using Microsoft.Extensions.Logging.Abstractions;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.OpenAI;

namespace ReActAgent.Tests.OpenAI;

/// <summary>
/// 验证 OpenAI 模型提供方的能力声明与客户端创建。
/// </summary>
public sealed class OpenAiModelProviderTests
{
    [Fact]
    public void Name_为openai_用于配置选择与日志标识()
    {
        var provider = CreateProvider();

        provider.Name.Should().Be("openai");
    }

    [Fact]
    public void SupportsStreaming_为真_支持SSE流式输出()
    {
        CreateProvider().SupportsStreaming.Should().BeTrue();
    }

    [Fact]
    public void SupportsNativeToolCalls_为真_支持原生函数调用()
    {
        CreateProvider().SupportsNativeToolCalls.Should().BeTrue();
    }

    [Fact]
    public void CreateChatModel_按画像创建_返回可用的模型客户端()
    {
        var provider = CreateProvider();

        var model = provider.CreateChatModel(new ModelProfile
        {
            Model = "gpt-4o-mini",
            BaseUrl = "https://example.com/v1",
            ApiKey = "sk-test",
        });

        model.Should().NotBeNull();
        model.Should().BeAssignableTo<IChatModel>();
    }

    [Fact]
    public void CreateChatModel_画像为null_抛出ArgumentNullException()
    {
        var provider = CreateProvider();

        var act = () => provider.CreateChatModel(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void 构造_参数为null_抛出ArgumentNullException()
    {
        var factoryAct = () => new OpenAiModelProvider(null!, NullLoggerFactory.Instance);
        factoryAct.Should().Throw<ArgumentNullException>();

        var loggerAct = () => new OpenAiModelProvider(new StubHttpClientFactory(), null!);
        loggerAct.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// 创建被测提供方。
    /// </summary>
    /// <returns>提供方实例。</returns>
    private static OpenAiModelProvider CreateProvider() =>
        new(new StubHttpClientFactory(), NullLoggerFactory.Instance);

    /// <summary>
    /// 只负责创建客户端的 HTTP 工厂替身。
    /// </summary>
    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
