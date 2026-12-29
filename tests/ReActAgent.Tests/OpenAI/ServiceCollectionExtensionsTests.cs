using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.OpenAI;
using ReActAgent.OpenAI.Extensions;

namespace ReActAgent.Tests.OpenAI;

/// <summary>
/// 验证 OpenAI 协议适配层的依赖注入装配。
/// </summary>
public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddOpenAiChatModel_注册模型客户端与提供方_均可解析()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddOpenAiChatModel()
            .BuildServiceProvider();

        provider.GetService<IChatModel>().Should().NotBeNull();
        provider.GetService<IModelProvider>().Should().NotBeNull();
        provider.GetService<IModelProvider>().Should().BeOfType<OpenAiModelProvider>();
    }

    [Fact]
    public void AddOpenAiChatModel_配置选项_选项按配置生效()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddOpenAiChatModel(options =>
            {
                options.BaseUrl = "https://example.com/v1";
                options.Model = "demo-model";
                options.ApiKey = "sk-test";
                options.TimeoutSeconds = 30;
            })
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<OpenAiOptions>>().Value;

        options.BaseUrl.Should().Be("https://example.com/v1");
        options.Model.Should().Be("demo-model");
        options.TimeoutSeconds.Should().Be(30);
    }

    [Fact]
    public void AddOpenAiChatModel_注册命名的HTTP客户端_可由工厂创建()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddOpenAiChatModel(options => options.TimeoutSeconds = 15)
            .BuildServiceProvider();

        var factory = provider.GetRequiredService<IHttpClientFactory>();
        var client = factory.CreateClient(OpenAiChatModel.HttpClientName);

        client.Timeout.Should().Be(TimeSpan.FromSeconds(15));
        client.DefaultRequestHeaders.Accept.Should().Contain(h => h.MediaType == "application/json");
    }

    [Fact]
    public void AddOpenAiChatModel_解析模型客户端_由容器构造OpenAiChatModel()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddOpenAiChatModel(options =>
            {
                options.ApiKey = "sk-test";
                options.Model = "demo-model";
            })
            .BuildServiceProvider();

        provider.GetRequiredService<IChatModel>().Should().BeOfType<OpenAiChatModel>();
    }

    [Fact]
    public void 构造_服务集合为null_抛出ArgumentNullException()
    {
        var act = () => ServiceCollectionExtensions.AddOpenAiChatModel(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
