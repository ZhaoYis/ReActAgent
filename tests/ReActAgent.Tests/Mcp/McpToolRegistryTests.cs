using System.Text.Json.Nodes;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Mcp;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 验证 MCP 工具注册表的发现、降级与命名规则。
/// </summary>
public sealed class McpToolRegistryTests
{
    [Fact]
    public async Task CreateAsync_初始化取消_释放已创建客户端后继续抛出()
    {
        using var cancellation = new CancellationTokenSource();
        var completedTransport = CreateTransport();
        var canceledTransport = new FakeMcpTransport
        {
            Responder = (method, _) =>
            {
                if (method == "initialize")
                {
                    cancellation.Cancel();
                }

                return method switch
                {
                    "initialize" => FakeMcpTransport.InitializeResult(),
                    _ => null
                };
            }
        };
        var clientFactory = new StubMcpClientFactory(new Dictionary<string, McpClient>
        {
            ["first"] = new(completedTransport, "first"),
            ["second"] = new(canceledTransport, "second")
        });

        var act = () => McpToolRegistryFactory.CreateAsync(
            new McpOptions
            {
                Enabled = true,
                Servers =
                {
                    new McpServerOptions { Name = "first" },
                    new McpServerOptions { Name = "second" }
                }
            },
            clientFactory,
            ct: cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        completedTransport.Disposed.Should().BeTrue();
        canceledTransport.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task InitializeAsync_单个服务器失败_其余服务器工具仍可用()
    {
        var working = CreateClient("working", FakeMcpTransport.Tool("list_issues", "列出工单"));
        var broken = CreateClient("broken", failOnList: true);

        await using var registry = new McpToolRegistry([new McpServerEntry(working), new McpServerEntry(broken)]);

        await registry.InitializeAsync();

        registry.Count.Should().Be(1);
        registry.Contains("mcp__working__list_issues").Should().BeTrue();
    }

    [Fact]
    public async Task Definitions_工具名带服务器前缀_避免与其它来源冲突()
    {
        var client = CreateClient("github", FakeMcpTransport.Tool("create_issue", "创建工单"));

        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);
        await registry.InitializeAsync();

        var definition = registry.Definitions.Should().ContainSingle().Subject;
        definition.Function.Name.Should().Be("mcp__github__create_issue");
        definition.Function.Description.Should().Be("创建工单");
    }

    [Fact]
    public async Task Resolve_工具不存在_抛出ToolNotFoundException()
    {
        var client = CreateClient("demo");

        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);
        await registry.InitializeAsync();

        var act = () => registry.Resolve("mcp__demo__missing");

        act.Should().Throw<ToolNotFoundException>();
    }

    [Fact]
    public async Task Resolve_工具存在_返回对应的工具实例()
    {
        var client = CreateClient("demo", FakeMcpTransport.Tool("echo", "回显"));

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
        var transport = CreateTransport();
        var client = new McpClient(transport, "demo");
        var registry = new McpToolRegistry([new McpServerEntry(client)]);

        await registry.InitializeAsync();
        await registry.DisposeAsync();

        // 释放后再次调用必须失败：否则子进程与 HTTP 连接会残留。
        var act = async () => await client.ListToolsAsync();
        await act.Should().ThrowAsync<ObjectDisposedException>();

        // 底层传输也必须被释放，否则 stdio 子进程会变成孤儿进程。
        transport.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task McpTool_调用远端成功_返回工具结果()
    {
        var client = CreateClient("demo", FakeMcpTransport.Tool("echo", "回显"));
        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);
        await registry.InitializeAsync();

        var tool = registry.Resolve("mcp__demo__echo");

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "call_1",
            FunctionName = "mcp__demo__echo",
            ArgumentsJson = """{"text":"hi"}"""
        });

        result.Content.Should().Be("远端结果");
        result.IsError.Should().BeFalse();
    }

    [Fact]
    public async Task McpTool_远端调用失败_抛出ToolExecutionException()
    {
        var client = CreateClient("demo", FakeMcpTransport.Tool("echo", "回显"), failOnCall: true);
        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);
        await registry.InitializeAsync();

        var tool = registry.Resolve("mcp__demo__echo");

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "call_1",
            FunctionName = "mcp__demo__echo",
            ArgumentsJson = "{}"
        });

        var exception = await act.Should().ThrowAsync<ToolExecutionException>();
        exception.Which.Message.Should().Contain("调用 MCP 工具");
    }

    private sealed class StubMcpClientFactory(IReadOnlyDictionary<string, McpClient> clients) : IMcpClientFactory
    {
        public McpClient Create(
            McpServerOptions options,
            Microsoft.Extensions.Logging.ILogger<McpClient>? logger = null,
            Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory = null)
        {
            return clients[options.Name];
        }
    }

    /// <summary>
    /// 创建一个可编程的 MCP 客户端。
    /// </summary>
    /// <param name="serverName">服务器名称。</param>
    /// <param name="tool">服务器提供的工具定义。</param>
    /// <param name="failOnList">是否让工具列举失败。</param>
    /// <param name="failOnCall">是否让工具调用失败。</param>
    /// <returns>客户端实例。</returns>
    private static McpClient CreateClient(
        string serverName,
        JsonObject? tool = null,
        bool failOnList = false,
        bool failOnCall = false)
    {
        return new McpClient(CreateTransport(tool, failOnList, failOnCall), serverName);
    }

    /// <summary>
    /// 创建一个按标准流程应答的传输替身。
    /// </summary>
    /// <param name="tool">服务器提供的工具定义。</param>
    /// <param name="failOnList">是否让工具列举失败。</param>
    /// <param name="failOnCall">是否让工具调用失败。</param>
    /// <returns>传输替身实例。</returns>
    private static FakeMcpTransport CreateTransport(
        JsonObject? tool = null,
        bool failOnList = false,
        bool failOnCall = false)
    {
        return new FakeMcpTransport
        {
            Responder = (method, _) => method switch
            {
                "server/discover" => null,
                "initialize" => FakeMcpTransport.InitializeResult(),
                "tools/list" => failOnList
                    ? null
                    : FakeMcpTransport.ToolsResult(tool ?? FakeMcpTransport.Tool("echo", "回显")),
                "tools/call" => failOnCall
                    ? null
                    : FakeMcpTransport.TextResult("远端结果"),
                _ => null
            }
        };
    }
}
