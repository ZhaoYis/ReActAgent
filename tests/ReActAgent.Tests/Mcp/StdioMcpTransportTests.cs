using ReActAgent.Mcp;
using ReActAgent.Mcp.Transports;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 验证 stdio 传输的失败路径。
/// </summary>
/// <remarks>
/// 成功路径需要真实的 MCP 服务器进程，放入集成测试；
/// 单测只覆盖不依赖具体 shell 的失败分支。
/// </remarks>
public sealed class StdioMcpTransportTests
{
    [Fact]
    public async Task ConnectAsync_未配置命令_抛出McpException()
    {
        var transport = new StdioMcpTransport(new McpServerOptions { Name = "demo", Transport = "stdio" });

        var act = async () => await transport.ConnectAsync();

        var exception = await act.Should().ThrowAsync<McpException>();
        exception.Which.Message.Should().Contain("Command");
    }

    [Fact]
    public async Task ConnectAsync_命令不存在_抛出McpException()
    {
        var transport = new StdioMcpTransport(new McpServerOptions
        {
            Name = "demo",
            Transport = "stdio",
            Command = "/definitely/not/existing/mcp-server",
        });

        var act = async () => await transport.ConnectAsync();

        var exception = await act.Should().ThrowAsync<McpException>();
        exception.Which.Message.Should().Contain("启动 MCP 服务器进程失败");
    }

    [Fact]
    public async Task SendAsync_未配置命令_抛出McpException()
    {
        var transport = new StdioMcpTransport(new McpServerOptions { Name = "demo", Transport = "stdio" });

        var act = async () => await transport.SendAsync("{}");

        await act.Should().ThrowAsync<McpException>();
    }

    [Fact]
    public async Task ReceiveAsync_未连接_抛出McpException()
    {
        var transport = new StdioMcpTransport(new McpServerOptions { Name = "demo", Transport = "stdio" });

        var act = async () => await transport.ReceiveAsync();

        await act.Should().ThrowAsync<McpException>();
    }

    [Fact]
    public async Task DisposeAsync_未连接_不抛异常()
    {
        var transport = new StdioMcpTransport(new McpServerOptions { Name = "demo", Transport = "stdio" });

        var act = async () => await transport.DisposeAsync();

        await act.Should().NotThrowAsync();
    }
}
