using System.Net;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.OpenAI;
using ReActAgent.Tests.Fakes;

namespace ReActAgent.Tests.OpenAI;

public sealed class OpenAiChatModelTests
{
    [Fact]
    public async Task CompleteAsync_正常响应_解析为领域模型()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson("""
                                                               {
                                                                 "id": "resp-1",
                                                                 "model": "gpt-test",
                                                                 "choices": [
                                                                   { "index": 0, "message": { "role": "assistant", "content": "你好" }, "finish_reason": "stop" }
                                                                 ],
                                                                 "usage": { "prompt_tokens": 3, "completion_tokens": 4, "total_tokens": 7 }
                                                               }
                                                               """);

        var model = CreateModel(handler);
        var response = await model.CompleteAsync(new ChatRequest { Messages = [ChatMessage.User("hi")] });

        response.Content.Should().Be("你好");
        response.FinishReason.Should().Be(FinishReason.Stop);
        response.Usage!.TotalTokens.Should().Be(7);

        handler.RequestBodies.Should().HaveCount(1);
        handler.RequestBodies[0].Should().Contain("\"model\":\"gpt-test\"");
    }

    [Fact]
    public async Task CompleteAsync_携带工具_请求体包含tools字段()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson("""
                                                               { "choices": [ { "message": { "role": "assistant", "content": "" }, "finish_reason": "stop" } ] }
                                                               """);

        var model = CreateModel(handler);
        var schema = System.Text.Json.JsonDocument
            .Parse("""{"type":"object","properties":{"text":{"type":"string"}}}""")
            .RootElement.Clone();

        await model.CompleteAsync(new ChatRequest
        {
            Messages = [ChatMessage.User("hi")],
            Tools =
            [
                new ToolDefinition
                {
                    Function = new ToolFunctionDefinition { Name = "echo", Description = "回显", Parameters = schema }
                }
            ]
        });

        handler.RequestBodies[0].Should().Contain("\"tools\"");
        handler.RequestBodies[0].Should().Contain("\"echo\"");
    }

    [Fact]
    public async Task CompleteAsync_返回401_抛出模型调用异常且标明状态码()
    {
        var handler =
            new StubHttpMessageHandler().EnqueueJson("""{"error":"invalid key"}""", HttpStatusCode.Unauthorized);
        var model = CreateModel(handler);

        var act = async () => await model.CompleteAsync(new ChatRequest { Messages = [ChatMessage.User("hi")] });

        var exception = await act.Should().ThrowAsync<ModelInvocationException>();
        exception.Which.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task CompleteAsync_返回429_抛出模型调用异常且标明状态码()
    {
        var handler =
            new StubHttpMessageHandler().EnqueueJson("""{"error":"rate limited"}""", HttpStatusCode.TooManyRequests);
        var model = CreateModel(handler);

        var act = async () => await model.CompleteAsync(new ChatRequest { Messages = [ChatMessage.User("hi")] });

        var exception = await act.Should().ThrowAsync<ModelInvocationException>();
        exception.Which.StatusCode.Should().Be(429);
    }

    [Fact]
    public async Task CompleteAsync_返回非JSON_抛出协议异常()
    {
        var handler = new StubHttpMessageHandler().EnqueueText("<html>not json</html>");
        var model = CreateModel(handler);

        var act = async () => await model.CompleteAsync(new ChatRequest { Messages = [ChatMessage.User("hi")] });

        await act.Should().ThrowAsync<ProtocolException>();
    }

    [Fact]
    public async Task StreamAsync_SSE响应_产出增量片段()
    {
        var handler = new StubHttpMessageHandler().EnqueueSse(
            """{"choices":[{"delta":{"content":"你"}}]}""",
            """{"choices":[{"delta":{"content":"好"}}]}""",
            """{"choices":[{"delta":{},"finish_reason":"stop"}]}""");

        var model = CreateModel(handler);
        var chunks = new List<ChatResponseChunk>();

        await foreach (var chunk in model.StreamAsync(new ChatRequest { Messages = [ChatMessage.User("hi")] }))
        {
            chunks.Add(chunk);
        }

        string.Concat(chunks.Select(c => c.ContentDelta)).Should().Be("你好");
        chunks.Should().Contain(c => c.FinishReason == FinishReason.Stop);
    }

    [Fact]
    public async Task StreamAsync_工具调用分片_按index产出分片()
    {
        var handler = new StubHttpMessageHandler().EnqueueSse(
            """{"choices":[{"delta":{"tool_calls":[{"index":0,"id":"c1","function":{"name":"echo","arguments":"{\"text\":"}}]}}]}""",
            """{"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"arguments":"\"hi\"}"}}]}}]}""");

        var model = CreateModel(handler);
        var deltas = new List<ToolCallDelta>();

        await foreach (var chunk in model.StreamAsync(new ChatRequest { Messages = [ChatMessage.User("hi")] }))
        {
            deltas.AddRange(chunk.ToolCallDeltas);
        }

        deltas.Should().HaveCount(2);
        deltas[0].Id.Should().Be("c1");
        deltas[0].FunctionName.Should().Be("echo");
        string.Concat(deltas.Select(d => d.ArgumentsDelta)).Should().Be("{\"text\":\"hi\"}");
    }

    private static OpenAiChatModel CreateModel(StubHttpMessageHandler handler)
    {
        return new OpenAiChatModel(
            new HttpClient(handler),
            new OpenAiOptions { BaseUrl = "https://api.test/v1", Model = "gpt-test", ApiKey = "test-key" });
    }
}
