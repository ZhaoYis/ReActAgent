using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Mcp;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 验证 MCP 工具注册表的发现、降级与命名规则。
/// </summary>
public sealed class McpToolRegistryTests
{
    [Fact]
    public async Task InitializeAsync_单个服务器失败_其余服务器工具仍可用()
    {
        var working = CreateClient("working", tools: """[ { "name": "list_issues", "description": "列出工单" } ]""");
        var broken = CreateClient("broken", tools: "[]", failOnList: true);

        await using var registry = new McpToolRegistry([new McpServerEntry(working), new McpServerEntry(broken)]);

        await registry.InitializeAsync();

        registry.Count.Should().Be(1);
        registry.Contains("mcp__working__list_issues").Should().BeTrue();
    }

    [Fact]
    public async Task Definitions_工具名带服务器前缀_避免与其它来源冲突()
    {
        var client = CreateClient("github", tools: """[ { "name": "create_issue", "description": "创建工单" } ]""");

        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);
        await registry.InitializeAsync();

        var definition = registry.Definitions.Should().ContainSingle().Subject;
        definition.Function.Name.Should().Be("mcp__github__create_issue");
        definition.Function.Description.Should().Be("创建工单");
    }

    [Fact]
    public async Task Resolve_工具不存在_抛出ToolNotFoundException()
    {
        var client = CreateClient("demo", tools: "[]");

        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);
        await registry.InitializeAsync();

        var act = () => registry.Resolve("mcp__demo__missing");

        act.Should().Throw<ToolNotFoundException>();
    }

    [Fact]
    public async Task Resolve_工具存在_返回对应的工具实例()
    {
        var client = CreateClient("demo", tools: """[ { "name": "echo", "description": "回显" } ]""");

        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);
        await registry.InitializeAsync();

        var tool = registry.Resolve("mcp__demo__echo");

        tool.Name.Should().Be("mcp__demo__echo");
        tool.Description.Should().Be("回显");
    }

    [Fact]
    public void Contains_名称为空_返回false()
    {
        var registry = new McpToolRegistry([]);

        registry.Contains(string.Empty).Should().BeFalse();
    }

    [Fact]
    public async Task DisposeAsync_释放注册表_各服务器客户端一并释放()
    {
        var transport = CreateTransport("[]");
        var client = new McpClient(transport, "demo");
        var registry = new McpToolRegistry([new McpServerEntry(client)]);

        await registry.InitializeAsync();
        await registry.DisposeAsync();

        transport.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task McpTool_调用远端成功_返回工具结果()
    {
        var client = CreateClient("demo", tools: """[ { "name": "echo", "description": "回显" } ]""");
        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);
        await registry.InitializeAsync();

        var tool = registry.Resolve("mcp__demo__echo");

        var result = await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "call_1",
            FunctionName = "mcp__demo__echo",
            ArgumentsJson = """{"text":"hi"}""",
        });

        result.Content.Should().Be("远端结果");
        result.IsError.Should().BeFalse();
    }

    [Fact]
    public async Task McpTool_远端调用失败_抛出ToolExecutionException()
    {
        var client = CreateClient("demo", tools: """[ { "name": "echo", "description": "回显" } ]""", failOnCall: true);
        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);
        await registry.InitializeAsync();

        var tool = registry.Resolve("mcp__demo__echo");

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "call_1",
            FunctionName = "mcp__demo__echo",
            ArgumentsJson = "{}",
        });

        var exception = await act.Should().ThrowAsync<ToolExecutionException>();
        exception.Which.Message.Should().Contain("调用 MCP 工具");
    }

    /// <summary>
    /// 创建一个可编程的 MCP 客户端。
    /// </summary>
    /// <param name="serverName">服务器名称。</param>
    /// <param name="tools">工具清单 JSON 片段。</param>
    /// <param name="failOnList">是否让工具列举失败。</param>
    /// <param name="failOnCall">是否让工具调用失败。</param>
    /// <returns>客户端实例。</returns>
    private static McpClient CreateClient(
        string serverName,
        string tools,
        bool failOnList = false,
        bool failOnCall = false) =>
        new(CreateTransport(tools, failOnList, failOnCall), serverName);

    /// <summary>
    /// 创建一个按标准流程应答的传输替身。
    /// </summary>
    /// <param name="tools">工具清单 JSON 片段。</param>
    /// <param name="failOnList">是否让工具列举失败。</param>
    /// <param name="failOnCall">是否让工具调用失败。</param>
    /// <returns>传输替身实例。</returns>
    private static FakeMcpTransport CreateTransport(
        string tools,
        bool failOnList = false,
        bool failOnCall = false) =>
        new()
        {
            Responder = message =>
            {
                var id = ReadId(message);
                var method = ReadMethod(message);

                if (method == "tools/list")
                {
                    return failOnList
                        ? FakeMcpTransport.Failure(id, -32000, "列举失败")
                        : FakeMcpTransport.Success(id, new { tools = System.Text.Json.JsonDocument.Parse(tools).RootElement.Clone() });
                }

                if (method == "tools/call")
                {
                    return failOnCall
                        ? FakeMcpTransport.Failure(id, -32000, "调用失败")
                        : FakeMcpTransport.Success(id, new { content = new[] { new { type = "text", text = "远端结果" } } });
                }

                return FakeMcpTransport.Success(id, new { protocolVersion = "2024-11-05" });
            },
        };

    /// <summary>
    /// 读取请求中的 id。
    /// </summary>
    /// <param name="message">请求 JSON 文本。</param>
    /// <returns>请求 id；不存在时返回 0。</returns>
    private static int ReadId(string message)
    {
        using var document = System.Text.Json.JsonDocument.Parse(message);
        return document.RootElement.TryGetProperty("id", out var id) ? id.GetInt32() : 0;
    }

    /// <summary>
    /// 读取请求中的方法名。
    /// </summary>
    /// <param name="message">请求 JSON 文本。</param>
    /// <returns>方法名；不存在时返回空字符串。</returns>
    private static string ReadMethod(string message)
    {
        using var document = System.Text.Json.JsonDocument.Parse(message);
        return document.RootElement.TryGetProperty("method", out var method) ? method.GetString() ?? string.Empty : string.Empty;
    }
}
