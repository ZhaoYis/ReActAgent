using System.Net;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.OpenAI;
using ReActAgent.Tests.Fakes;

namespace ReActAgent.Tests.OpenAI;

/// <summary>
/// 验证 OpenAI 协议的向量化实现。
/// </summary>
public sealed class OpenAiEmbeddingModelTests
{
    [Fact]
    public async Task EmbedAsync_正常响应_按index顺序返回向量()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson("""
                                                               {
                                                                 "model": "text-embedding-test",
                                                                 "data": [
                                                                   { "index": 1, "embedding": [0.3, 0.4] },
                                                                   { "index": 0, "embedding": [0.1, 0.2] }
                                                                 ]
                                                               }
                                                               """);

        var model = CreateModel(handler);
        var vectors = await model.EmbedAsync(["甲", "乙"]);

        vectors.Should().HaveCount(2);
        vectors[0][0].Should().Be(0.1f);
        vectors[1][0].Should().Be(0.3f);

        handler.RequestBodies.Should().HaveCount(1);
        handler.RequestBodies[0].Should().Contain("\"input\"");
        handler.RequestBodies[0].Should().Contain("text-embedding-test");
    }

    [Fact]
    public async Task EmbedAsync_空输入_不发请求直接返回空集合()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);

        var vectors = await model.EmbedAsync([]);

        vectors.Should().BeEmpty();
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task EmbedAsync_服务端报错_抛出模型调用异常并带上状态码()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson("""{"error":"boom"}""", HttpStatusCode.TooManyRequests);
        var model = CreateModel(handler);

        var act = async () => await model.EmbedAsync(["甲"]);

        var exception = await act.Should().ThrowAsync<ModelInvocationException>();
        exception.Which.StatusCode.Should().Be(429);
    }

    [Fact]
    public async Task EmbedAsync_响应体非法_抛出协议异常()
    {
        var handler = new StubHttpMessageHandler().EnqueueText("这不是 JSON");
        var model = CreateModel(handler);

        var act = async () => await model.EmbedAsync(["甲"]);

        await act.Should().ThrowAsync<ProtocolException>();
    }

    [Fact]
    public async Task EmbedAsync_向量数量与输入不一致_抛出协议异常()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson("""
                                                               { "data": [ { "index": 0, "embedding": [0.1] } ] }
                                                               """);

        var model = CreateModel(handler);

        var act = async () => await model.EmbedAsync(["甲", "乙"]);

        await act.Should().ThrowAsync<ProtocolException>();
    }

    private static OpenAiEmbeddingModel CreateModel(StubHttpMessageHandler handler)
    {
        return new OpenAiEmbeddingModel(
            new StubHttpClientFactory(new HttpClient(handler)),
            Options.Create(new OpenAiEmbeddingOptions
            {
                BaseUrl = "https://example.test/v1",
                ApiKey = "test-key",
                Model = "text-embedding-test"
            }));
    }
}
