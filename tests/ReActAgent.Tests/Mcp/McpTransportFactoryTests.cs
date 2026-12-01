using ModelContextProtocol.Client;
using ReActAgent.Mcp;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 验证 MCP 配置到官方 SDK 传输通道的映射规则。
/// </summary>
public sealed class McpTransportFactoryTests
{
    [Fact]
    public void Create_stdio传输_生成子进程传输通道()
    {
        var factory = new SdkMcpTransportFactory();

        var transport = factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = "stdio",
            Command = "node",
            Arguments = { "server.js" },
            WorkingDirectory = "/tmp",
            Environment = { ["TOKEN"] = "x" },
        });

        transport.Should().BeOfType<StdioClientTransport>();
    }

    [Theory]
    [InlineData("http")]
    [InlineData("https")]
    [InlineData("sse")]
    [InlineData("streamable-http")]
    public void Create_http类传输_生成HTTP传输通道(string transport)
    {
        var factory = new SdkMcpTransportFactory();

        var created = factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = transport,
            Url = "https://example.com/mcp",
        });

        created.Should().BeOfType<HttpClientTransport>();
    }

    [Fact]
    public void Create_stdio缺少命令_抛出McpException()
    {
        var factory = new SdkMcpTransportFactory();

        var act = () => factory.Create(new McpServerOptions { Name = "demo", Transport = "stdio" });

        act.Should().Throw<McpException>().Which.Message.Should().Contain("Command");
    }

    [Fact]
    public void Create_http缺少地址_抛出McpException()
    {
        var factory = new SdkMcpTransportFactory();

        var act = () => factory.Create(new McpServerOptions { Name = "demo", Transport = "http" });

        act.Should().Throw<McpException>().Which.Message.Should().Contain("Url");
    }

    [Fact]
    public void Create_http地址不合法_抛出McpException()
    {
        var factory = new SdkMcpTransportFactory();

        var act = () => factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = "http",
            Url = "不是地址",
        });

        act.Should().Throw<McpException>().Which.Message.Should().Contain("绝对地址");
    }

    [Fact]
    public void Create_未知传输方式_抛出McpException并列出可选值()
    {
        var factory = new SdkMcpTransportFactory();

        var act = () => factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = "carrier-pigeon",
            Url = "https://example.com/mcp",
        });

        var exception = act.Should().Throw<McpException>().Which;
        exception.Message.Should().Contain("carrier-pigeon");
        exception.Message.Should().Contain("streamable-http");
    }

    [Fact]
    public void Create_http配置OAuth但缺少回调地址_抛出McpException()
    {
        var factory = new SdkMcpTransportFactory();

        var act = () => factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = "http",
            Url = "https://example.com/mcp",
            OAuth = new McpOAuthOptions { ClientId = "client" },
        });

        act.Should().Throw<McpException>().Which.Message.Should().Contain("RedirectUri");
    }

    [Fact]
    public void Create_http配置完整OAuth_生成传输通道()
    {
        var factory = new SdkMcpTransportFactory();

        var act = () => factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = "http",
            Url = "https://example.com/mcp",
            OAuth = new McpOAuthOptions
            {
                ClientId = "client",
                RedirectUri = "https://localhost/callback",
                Scopes = { "mcp:read" },
            },
        });

        act.Should().NotThrow();
    }
}
