using System.Text.Json;
using System.Text.Json.Nodes;
using ReActAgent.Mcp;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 验证 MCP 客户端在官方 SDK 之上的适配行为。
/// </summary>
public sealed class McpClientTests
{
    [Fact]
    public async Task InitializeAsync_服务端正常响应_握手完成且工具可列举()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();

        // SDK 先发 server/discover，服务端不支持时回退到 initialize 握手。
        transport.SentMethods.Should().Contain("initialize");
    }

    [Fact]
    public async Task InitializeAsync_重复调用_只建立一次连接()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();
        await client.InitializeAsync();

        transport.SentMethods.Count(m => m == "initialize").Should().Be(1);
    }

    [Fact]
    public async Task ListToolsAsync_返回两个工具_映射为描述符且保留Schema()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "github");

        await client.InitializeAsync();
        var tools = await client.ListToolsAsync();

        tools.Should().HaveCount(2);
        tools[0].Name.Should().Be("create_issue");
        tools[0].Description.Should().Be("创建工单");
        tools[0].InputSchema.GetProperty("type").GetString().Should().Be("object");
        tools[1].Name.Should().Be("list_issues");
    }

    [Fact]
    public async Task CallToolAsync_返回文本内容_作为观测返回()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();
        var content = await client.CallToolAsync("echo", """{"text":"hi"}""");

        content.Should().Be("echo:hi");
    }

    [Fact]
    public async Task CallToolAsync_参数保真_大整数与特殊字符原样送达()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();
        await client.CallToolAsync("echo", """{"big":12345678901234567890,"text":"中文\n换行"}""");

        var parameters = transport.SentParameters.Last(p => p is not null)!;
        var arguments = parameters["arguments"]!.AsObject();

        // 数值必须原样到达：一旦被反序列化成 double 就会丢精度。
        arguments["big"]!.ToJsonString().Should().Be("12345678901234567890");
        arguments["text"]!.GetValue<string>().Should().Be("中文\n换行");
    }

    [Fact]
    public async Task CallToolAsync_参数不是合法JSON_按空参数调用()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();
        await client.CallToolAsync("echo", "不是 JSON");

        var parameters = transport.SentParameters.Last(p => p is not null)!;
        parameters["arguments"]!.AsObject().Count.Should().Be(0);
    }

    [Fact]
    public async Task CallToolAsync_服务端标记失败_抛出McpException并携带原因()
    {
        var transport = CreateTransport(callIsError: true);
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();

        var act = async () => await client.CallToolAsync("echo", "{}");

        var exception = await act.Should().ThrowAsync<McpException>();
        exception.Which.Message.Should().Contain("工具失败");
        exception.Which.ServerName.Should().Be("demo");
    }

    [Fact]
    public async Task CallToolAsync_服务端返回协议错误_抛出McpException()
    {
        var transport = new FakeMcpTransport
        {
            Responder = (method, _) => method switch
            {
                "server/discover" => null,
                "initialize" => FakeMcpTransport.InitializeResult(),
                "tools/call" => null,
                _ => FakeMcpTransport.TextResult("ok"),
            },
        };

        await using var client = new McpClient(transport, "demo");
        await client.InitializeAsync();

        var act = async () => await client.CallToolAsync("echo", "{}");

        await act.Should().ThrowAsync<McpException>();
    }

    [Fact]
    public async Task DisposeAsync_之后调用_抛出ObjectDisposedException()
    {
        var transport = CreateTransport();
        var client = new McpClient(transport, "demo");

        await client.InitializeAsync();
        await client.DisposeAsync();

        var act = async () => await client.ListToolsAsync();

        await act.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task ListToolsAsync_连接前取消_抛出取消异常而不是失败观测()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "demo");

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = async () => await client.ListToolsAsync(cts.Token);

        // 取消必须原样上抛：说成"调用失败"会让调用方无法区分中断与故障。
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void ParseArguments_空文本_返回空字典()
    {
        McpClient.ParseArguments("  ").Should().BeEmpty();
    }

    [Fact]
    public void ParseArguments_非对象JSON_返回空字典()
    {
        McpClient.ParseArguments("[1,2]").Should().BeEmpty();
    }

    [Fact]
    public void ParseArguments_非法JSON_返回空字典()
    {
        McpClient.ParseArguments("{不是 json}").Should().BeEmpty();
    }

    /// <summary>
    /// 创建一个应答标准流程的传输替身。
    /// </summary>
    private static FakeMcpTransport CreateTransport(bool callIsError = false)
    {
        return new FakeMcpTransport
        {
            Responder = (method, parameters) => method switch
            {
                "server/discover" => null,
                "initialize" => FakeMcpTransport.InitializeResult(),
                "tools/list" => FakeMcpTransport.ToolsResult(
                    FakeMcpTransport.Tool("create_issue", "创建工单"),
                    FakeMcpTransport.Tool("list_issues", "列出工单")),
                "tools/call" => FakeMcpTransport.TextResult(
                    callIsError ? "工具失败" : DescribeCall(parameters),
                    callIsError),
                _ => null,
            },
        };
    }

    /// <summary>
    /// 描述一次工具调用的参数，便于断言参数保真。
    /// </summary>
    private static string DescribeCall(JsonNode? parameters)
    {
        var arguments = parameters?["arguments"]?.AsObject();
        var text = arguments?["text"]?.GetValue<string>() ?? string.Empty;
        return $"echo:{text}";
    }
}
