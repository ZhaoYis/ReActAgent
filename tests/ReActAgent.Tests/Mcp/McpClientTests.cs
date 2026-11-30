using System.Text.Json;
using ReActAgent.Mcp;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 验证 MCP 客户端的 JSON-RPC 协议流程。
/// </summary>
public sealed class McpClientTests
{
    [Fact]
    public async Task InitializeAsync_服务端正常响应_握手完成且已发送initialized通知()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();

        transport.Connected.Should().BeTrue();
        transport.SentMethods.Should().Contain("initialize");
        transport.SentMethods.Should().Contain("notifications/initialized");
    }

    [Fact]
    public async Task InitializeAsync_服务端返回错误_抛出McpException()
    {
        var transport = new FakeMcpTransport
        {
            Responder = message => FakeMcpTransport.Failure(ReadId(message), -32000, "初始化被拒绝"),
        };
        await using var client = new McpClient(transport, "demo");

        var act = async () => await client.InitializeAsync();

        var exception = await act.Should().ThrowAsync<McpException>();
        exception.Which.Message.Should().Contain("初始化被拒绝");
    }

    [Fact]
    public async Task ListToolsAsync_返回两个工具_映射为描述符且保留Schema()
    {
        var transport = CreateTransport(toolsJson: """
            [
              { "name": "create_issue", "description": "创建工单", "inputSchema": { "type": "object", "properties": { "title": { "type": "string" } } } },
              { "name": "list_issues", "description": "列出工单", "inputSchema": { "type": "object" } }
            ]
            """);
        await using var client = new McpClient(transport, "github");

        await client.InitializeAsync();
        var tools = await client.ListToolsAsync();

        tools.Should().HaveCount(2);
        tools[0].Name.Should().Be("create_issue");
        tools[0].Description.Should().Be("创建工单");
        tools[0].InputSchema.GetProperty("properties").GetProperty("title").GetProperty("type").GetString()
            .Should().Be("string");
    }

    [Fact]
    public async Task ListToolsAsync_工具缺少name字段_被跳过()
    {
        var transport = CreateTransport(toolsJson: """
            [
              { "description": "没有名字" },
              { "name": "valid_tool", "description": "正常" }
            ]
            """);
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();
        var tools = await client.ListToolsAsync();

        tools.Should().HaveCount(1);
        tools[0].Name.Should().Be("valid_tool");
    }

    [Fact]
    public async Task ListToolsAsync_未初始化直接调用_抛出McpException()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "demo");

        var act = async () => await client.ListToolsAsync();

        var exception = await act.Should().ThrowAsync<McpException>();
        exception.Which.Message.Should().Contain("尚未初始化");
    }

    [Fact]
    public async Task CallToolAsync_返回文本内容数组_拼接为换行分隔文本()
    {
        var transport = CreateTransport(callResultJson: """
            { "content": [ { "type": "text", "text": "第一段" }, { "type": "text", "text": "第二段" } ] }
            """);
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();
        var content = await client.CallToolAsync("echo", """{"text":"hi"}""");

        content.Should().Be("第一段" + Environment.NewLine + "第二段");
    }

    [Fact]
    public async Task CallToolAsync_服务端返回错误_抛出McpException()
    {
        var transport = new FakeMcpTransport
        {
            Responder = message => ReadMethod(message) == "tools/call"
                ? FakeMcpTransport.Failure(ReadId(message), -32602, "参数不合法")
                : FakeMcpTransport.Success(ReadId(message), new { }),
        };
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();

        var act = async () => await client.CallToolAsync("echo", "{}");

        var exception = await act.Should().ThrowAsync<McpException>();
        exception.Which.Message.Should().Contain("参数不合法");
    }

    [Fact]
    public async Task CallToolAsync_参数不是合法JSON_传空对象给服务端()
    {
        var transport = CreateTransport();
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();
        await client.CallToolAsync("echo", "不是JSON");

        var callRequest = transport.SentMessages
            .Select(m => JsonDocument.Parse(m))
            .First(d => d.RootElement.TryGetProperty("method", out var method) && method.GetString() == "tools/call");

        using var document = callRequest;
        var arguments = document.RootElement.GetProperty("params").GetProperty("arguments");
        arguments.EnumerateObject().Should().BeEmpty();
    }

    [Fact]
    public async Task 连接被关闭_挂起的请求以异常结束()
    {
        var transport = new FakeMcpTransport
        {
            Responder = message => ReadMethod(message) == "tools/list"
                ? null
                : FakeMcpTransport.Success(ReadId(message), new { }),
        };
        await using var client = new McpClient(transport, "demo");

        await client.InitializeAsync();

        var pending = client.ListToolsAsync();
        transport.Close();

        var act = async () => await pending;
        await act.Should().ThrowAsync<McpException>();
    }

    [Fact]
    public void HandleMessage_收到无法解析的JSON_被忽略不抛出()
    {
        var transport = CreateTransport();
        var client = new McpClient(transport, "demo");

        var act = () => client.HandleMessage("这不是 JSON");

        act.Should().NotThrow();
    }

    [Fact]
    public void HandleMessage_收到没有id的通知_被忽略不抛出()
    {
        var transport = CreateTransport();
        var client = new McpClient(transport, "demo");

        var act = () => client.HandleMessage("""{"jsonrpc":"2.0","method":"notifications/message"}""");

        act.Should().NotThrow();
    }

    [Fact]
    public async Task DisposeAsync_释放后_传输通道一并释放()
    {
        var transport = CreateTransport();
        var client = new McpClient(transport, "demo");

        await client.InitializeAsync();
        await client.DisposeAsync();

        transport.Disposed.Should().BeTrue();
    }

    /// <summary>
    /// 创建一个按标准流程应答的传输替身。
    /// </summary>
    /// <param name="toolsJson">工具清单 JSON 片段。</param>
    /// <param name="callResultJson">调用结果 JSON 片段。</param>
    /// <returns>传输替身实例。</returns>
    private static FakeMcpTransport CreateTransport(
        string toolsJson = "[]",
        string callResultJson = """{ "content": [ { "type": "text", "text": "ok" } ] }""")
    {
        var transport = new FakeMcpTransport
        {
            Responder = message => ReadMethod(message) switch
            {
                "tools/list" => FakeMcpTransport.Success(ReadId(message), new { tools = JsonDocument.Parse(toolsJson).RootElement.Clone() }),
                "tools/call" => FakeMcpTransport.Success(ReadId(message), JsonDocument.Parse(callResultJson).RootElement.Clone()),
                _ => FakeMcpTransport.Success(ReadId(message), new { protocolVersion = "2024-11-05" }),
            },
        };

        return transport;
    }

    /// <summary>
    /// 读取请求中的 id。
    /// </summary>
    /// <param name="message">请求 JSON 文本。</param>
    /// <returns>请求 id；不存在时返回 0。</returns>
    private static int ReadId(string message)
    {
        using var document = JsonDocument.Parse(message);
        return document.RootElement.TryGetProperty("id", out var id) ? id.GetInt32() : 0;
    }

    /// <summary>
    /// 读取请求中的方法名。
    /// </summary>
    /// <param name="message">请求 JSON 文本。</param>
    /// <returns>方法名；不存在时返回空字符串。</returns>
    private static string ReadMethod(string message)
    {
        using var document = JsonDocument.Parse(message);
        return document.RootElement.TryGetProperty("method", out var method) ? method.GetString() ?? string.Empty : string.Empty;
    }
}
