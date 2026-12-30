using Microsoft.Extensions.Logging.Abstractions;
using ReActAgent.Abstractions;
using ReActAgent.OpenAI;
using ReActAgent.Tests.Fakes;

namespace ReActAgent.Tests.OpenAI;

/// <summary>
/// 验证按配置创建模型客户端的工厂。
/// </summary>
/// <remarks>
/// 备用项的展开规则决定故障转移是否真的切到了另一家服务：
/// 漏抄一个字段，备用模型就会静默退回框架默认值。
/// </remarks>
public sealed class OpenAiModelClientFactoryTests
{
    [Fact]
    public void CreateModels_未配置备用项_只返回主模型()
    {
        var models = CreateModels(new OpenAiOptions { Model = "main" });

        models.Should().HaveCount(1);
        models[0].Should().BeOfType<OpenAiChatModel>();
    }

    [Fact]
    public void CreateModels_配置备用项_按顺序返回主模型与备用模型()
    {
        var options = new OpenAiOptions { Model = "main" };
        options.Fallbacks.Add(new OpenAiFallbackOptions { Model = "backup-1" });
        options.Fallbacks.Add(new OpenAiFallbackOptions { Model = "backup-2" });

        var models = CreateModels(options);

        models.Should().HaveCount(3);
        models.Should().AllBeOfType<OpenAiChatModel>();
    }

    [Fact]
    public void CreateFallbackOptions_备用项未给凭据_沿用主配置凭据()
    {
        var primary = new OpenAiOptions { ApiKey = "sk-main", Model = "main" };
        var fallback = new OpenAiFallbackOptions { Model = "backup" };

        var options = OpenAiModelClientFactory.CreateFallbackOptions(primary, fallback);

        options.ApiKey.Should().Be("sk-main");
        options.Model.Should().Be("backup");
    }

    [Fact]
    public void CreateFallbackOptions_备用项给了凭据_覆盖主配置凭据()
    {
        var primary = new OpenAiOptions { ApiKey = "sk-main" };
        var fallback = new OpenAiFallbackOptions { ApiKey = "sk-backup" };

        var options = OpenAiModelClientFactory.CreateFallbackOptions(primary, fallback);

        options.ApiKey.Should().Be("sk-backup");
    }

    [Fact]
    public void CreateFallbackOptions_其余参数_沿用主配置()
    {
        // 逐字段手抄每加一个参数就会漏一个：这里守住"其余参数沿用主配置"这条规则。
        var primary = new OpenAiOptions
        {
            TimeoutSeconds = 42,
            Temperature = 0.3,
            MaxTokens = 512,
            IncludeUsageInStream = false
        };

        primary.ExtraHeaders["X-Trace"] = "on";

        var options = OpenAiModelClientFactory.CreateFallbackOptions(primary, new OpenAiFallbackOptions());

        options.TimeoutSeconds.Should().Be(42);
        options.Temperature.Should().Be(0.3);
        options.MaxTokens.Should().Be(512);
        options.IncludeUsageInStream.Should().BeFalse();
        options.ExtraHeaders["X-Trace"].Should().Be("on");
    }

    [Fact]
    public void CreateModels_依赖为null_抛出ArgumentNullException()
    {
        var act = () => OpenAiModelClientFactory.CreateModels(null!, new OpenAiOptions(), NullLoggerFactory.Instance);

        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// 用一个不会发起真实请求的 HTTP 客户端工厂创建模型客户端。
    /// </summary>
    /// <param name="options">协议配置。</param>
    /// <returns>模型客户端列表。</returns>
    private static IReadOnlyList<IChatModel> CreateModels(OpenAiOptions options)
    {
        return OpenAiModelClientFactory.CreateModels(
            new StubHttpClientFactory(),
            options,
            NullLoggerFactory.Instance);
    }

    /// <summary>
    /// 只创建客户端、不发起真实请求的 HTTP 客户端工厂。
    /// </summary>
    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        /// <inheritdoc/>
        public HttpClient CreateClient(string name)
        {
            return new HttpClient(new StubHttpMessageHandler());
        }
    }
}
