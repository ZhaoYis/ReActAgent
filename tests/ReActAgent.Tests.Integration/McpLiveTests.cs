using ReActAgent.Mcp;
using ReActAgent.Mcp.Transports;

namespace ReActAgent.Tests.Integration;

/// <summary>
/// 针对真实 MCP 服务器的集成测试。
/// </summary>
/// <remarks>
/// <para>前置条件：设置 <c>MCP_TEST_COMMAND</c>（可执行文件）与可选的
/// <c>MCP_TEST_ARGS</c>（以空格分隔的参数）。缺少时自动跳过。</para>
/// <para>例：<c>MCP_TEST_COMMAND=npx</c>、
/// <c>MCP_TEST_ARGS=-y @modelcontextprotocol/server-everything</c>。</para>
/// </remarks>
[Trait("Category", "Integration")]
public sealed class McpLiveTests
{
    [Fact]
    public async Task 真实MCP服务器_初始化并列举工具_工具可被发现()
    {
        var command = Environment.GetEnvironmentVariable("MCP_TEST_COMMAND");
        if (string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        var options = new McpServerOptions
        {
            Name = "live",
            Transport = "stdio",
            Command = command,
            TimeoutSeconds = 60,
        };

        var arguments = Environment.GetEnvironmentVariable("MCP_TEST_ARGS");
        if (!string.IsNullOrWhiteSpace(arguments))
        {
            foreach (var argument in arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                options.Arguments.Add(argument);
            }
        }

        await using var transport = new StdioMcpTransport(options);
        await using var client = new McpClient(transport, "live");

        await client.InitializeAsync();
        var tools = await client.ListToolsAsync();

        tools.Should().NotBeEmpty();
        tools.Should().OnlyContain(t => !string.IsNullOrWhiteSpace(t.Name));
    }

    [Fact]
    public async Task 真实MCP服务器_注册表发现工具_工具名带服务器前缀()
    {
        var command = Environment.GetEnvironmentVariable("MCP_TEST_COMMAND");
        if (string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        var options = new McpServerOptions
        {
            Name = "live",
            Transport = "stdio",
            Command = command,
            TimeoutSeconds = 60,
        };

        var arguments = Environment.GetEnvironmentVariable("MCP_TEST_ARGS");
        if (!string.IsNullOrWhiteSpace(arguments))
        {
            foreach (var argument in arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                options.Arguments.Add(argument);
            }
        }

        await using var transport = new StdioMcpTransport(options);
        var client = new McpClient(transport, "live");
        await using var registry = new McpToolRegistry([new McpServerEntry(client)]);

        await registry.InitializeAsync();

        registry.Count.Should().BeGreaterThan(0);
        registry.Definitions.Should().OnlyContain(d => d.Function.Name.StartsWith("mcp__live__", StringComparison.Ordinal));
    }
}
