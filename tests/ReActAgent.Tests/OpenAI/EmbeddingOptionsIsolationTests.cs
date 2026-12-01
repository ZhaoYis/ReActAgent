using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.OpenAI;
using ReActAgent.OpenAI.Extensions;

namespace ReActAgent.Tests.OpenAI;

/// <summary>
/// 验证嵌入模型与聊天模型的配置互不干扰。
/// </summary>
public sealed class EmbeddingOptionsIsolationTests
{
    [Fact]
    public void 同时注册聊天与嵌入模型_聊天模型的Model不被覆盖()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOpenAiChatModel(options => options.Model = "chat-model");
        services.AddOpenAiEmbeddingModel(options => options.Model = "embedding-model");

        using var provider = services.BuildServiceProvider();

        var chat = provider.GetRequiredService<IOptions<OpenAiOptions>>().Value;
        var embedding = provider.GetRequiredService<IOptions<OpenAiEmbeddingOptions>>().Value;

        chat.Model.Should().Be("chat-model");
        embedding.Model.Should().Be("embedding-model");
    }
}
