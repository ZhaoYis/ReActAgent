using System.Net;
using System.Text.Json;
using ReActAgent.Mcp;
using ReActAgent.Mcp.Transports;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 验证 HTTP 传输的请求与响应处理。
/// </summary>
public sealed class HttpMcpTransportTests
{
    [Fact]
    public async Task ConnectAsync_未配置地址_抛出McpException()
    {
        var transport = new HttpMcpTransport(new McpServerOptions { Name = "demo" }, new HttpClient());

        var act = async () => await transport.ConnectAsync();

        var exception = await act.Should().ThrowAsync<McpException>();
        exception.Which.Message.Should().Contain("Url");
    }

    [Fact]
    public async Task SendAsync_发送请求_方法为POST且请求体为JSONRPC消息()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson("""{"jsonrpc":"2.0","id":1,"result":{}}""");
        var transport = CreateTransport(handler);

        await transport.ConnectAsync();
        await transport.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize"}""");

        handler.Requests.Should().HaveCount(1);
        handler.Requests[0].Method.Should().Be(HttpMethod.Post);
        handler.RequestBodies[0].Should().Contain("initialize");
    }

    [Fact]
    public async Task SendAsync_服务端返回JSON_消息进入接收队列()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson("""{"jsonrpc":"2.0","id":1,"result":{"ok":true}}""");
        var transport = CreateTransport(handler);

        await transport.ConnectAsync();
        await transport.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize"}""");

        var message = await transport.ReceiveAsync();

        message.Should().NotBeNull();
        using var document = JsonDocument.Parse(message!);
        document.RootElement.GetProperty("id").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task SendAsync_服务端返回SSE_取首个事件的数据()
    {
        var handler = new StubHttpMessageHandler()
            .EnqueueText("event: message\ndata: {\"jsonrpc\":\"2.0\",\"id\":7,\"result\":{}}\n\n", HttpStatusCode.OK);
        var transport = CreateTransport(handler);

        await transport.ConnectAsync();
        await transport.SendAsync("""{"jsonrpc":"2.0","id":7,"method":"initialize"}""");

        var message = await transport.ReceiveAsync();

        message.Should().NotBeNull();
        using var document = JsonDocument.Parse(message!);
        document.RootElement.GetProperty("id").GetInt32().Should().Be(7);
    }

    [Fact]
    public async Task SendAsync_服务端返回错误状态码_抛出McpException()
    {
        var handler = new StubHttpMessageHandler().EnqueueText("服务异常", HttpStatusCode.InternalServerError);
        var transport = CreateTransport(handler);

        await transport.ConnectAsync();

        var act = async () => await transport.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize"}""");

        var exception = await act.Should().ThrowAsync<McpException>();
        exception.Which.Message.Should().Contain("500");
    }

    [Fact]
    public async Task SendAsync_响应体不是JSON_不产生消息()
    {
        var handler = new StubHttpMessageHandler().EnqueueText("这不是 JSON");
        var transport = CreateTransport(handler);

        await transport.ConnectAsync();
        await transport.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize"}""");

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var act = async () => await transport.ReceiveAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task SendAsync_未配置地址_抛出McpException()
    {
        var transport = new HttpMcpTransport(new McpServerOptions { Name = "demo" }, new HttpClient());

        var act = async () => await transport.SendAsync("{}");

        await act.Should().ThrowAsync<McpException>();
    }

    /// <summary>
    /// 创建指向测试替身的 HTTP 传输。
    /// </summary>
    /// <param name="handler">HTTP 测试替身。</param>
    /// <returns>传输实例。</returns>
    private static HttpMcpTransport CreateTransport(StubHttpMessageHandler handler) =>
        new(
            new McpServerOptions { Name = "demo", Transport = "http", Url = "http://localhost:8931/mcp" },
            new HttpClient(handler));
}
