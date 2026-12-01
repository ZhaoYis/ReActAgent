using ModelContextProtocol.Client;
using ReActAgent.Mcp;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 验证 MCP 配置到官方 SDK 传输选项的映射规则。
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

    [Fact]
    public void CreateStdioOptions_配置完整_映射到SDK选项()
    {
        var options = new McpServerOptions
        {
            Name = "demo",
            Transport = "stdio",
            Command = "node",
            Arguments = { "server.js", "--flag" },
            WorkingDirectory = "/tmp",
            Environment = { ["TOKEN"] = "x" },
            TimeoutSeconds = 12,
        };

        var sdkOptions = SdkMcpTransportFactory.CreateStdioOptions(options);

        sdkOptions.Command.Should().Be("node");
        sdkOptions.Arguments.Should().Equal("server.js", "--flag");
        sdkOptions.WorkingDirectory.Should().Be("/tmp");
        sdkOptions.EnvironmentVariables!["TOKEN"].Should().Be("x");
        sdkOptions.ShutdownTimeout.Should().Be(TimeSpan.FromSeconds(12));
    }

    [Theory]
    [InlineData("http", HttpTransportMode.AutoDetect)]
    [InlineData("https", HttpTransportMode.AutoDetect)]
    [InlineData("sse", HttpTransportMode.Sse)]
    [InlineData("streamable-http", HttpTransportMode.StreamableHttp)]
    public void Create_http类传输_按配置映射传输模式(string transport, HttpTransportMode expected)
    {
        var factory = new SdkMcpTransportFactory();

        var created = factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = transport,
            Url = "https://example.com/mcp",
        });

        created.Should().BeOfType<HttpClientTransport>();

        var sdkOptions = SdkMcpTransportFactory.CreateHttpOptions(
            new McpServerOptions { Name = "demo", Transport = transport, Url = "https://example.com/mcp" },
            expected);

        sdkOptions.TransportMode.Should().Be(expected);
    }

    [Fact]
    public void CreateHttpOptions_配置附加头与会话标识_映射到SDK选项()
    {
        var options = new McpServerOptions
        {
            Name = "demo",
            Transport = "http",
            Url = "https://example.com/mcp",
            Headers = { ["X-Tenant"] = "team-a" },
            SessionId = "session-42",
            TimeoutSeconds = 9,
        };

        var sdkOptions = SdkMcpTransportFactory.CreateHttpOptions(options, HttpTransportMode.AutoDetect);

        sdkOptions.AdditionalHeaders!["X-Tenant"].Should().Be("team-a");
        sdkOptions.KnownSessionId.Should().Be("session-42");
        sdkOptions.ConnectionTimeout.Should().Be(TimeSpan.FromSeconds(9));
    }

    [Fact]
    public void CreateHttpOptions_配置OAuth_映射到SDK选项()
    {
        var options = new McpServerOptions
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
        };

        var sdkOptions = SdkMcpTransportFactory.CreateHttpOptions(options, HttpTransportMode.AutoDetect);

        sdkOptions.OAuth.Should().NotBeNull();
        sdkOptions.OAuth!.ClientId.Should().Be("client");
        sdkOptions.OAuth.RedirectUri.Should().Be(new Uri("https://localhost/callback"));
        sdkOptions.OAuth.Scopes.Should().Equal("mcp:read");
    }

    [Fact]
    public void CreateHttpOptions_密钥指向环境变量_优先取环境变量中的值()
    {
        const string VariableName = "REACTAGENT_TEST_MCP_CLIENT_SECRET";
        Environment.SetEnvironmentVariable(VariableName, "来自环境变量");

        try
        {
            var options = new McpServerOptions
            {
                Name = "demo",
                Transport = "http",
                Url = "https://example.com/mcp",
                OAuth = new McpOAuthOptions
                {
                    RedirectUri = "https://localhost/callback",
                    ClientSecret = "写在配置里的值",
                    ClientSecretEnvironmentVariable = VariableName,
                },
            };

            var sdkOptions = SdkMcpTransportFactory.CreateHttpOptions(options, HttpTransportMode.AutoDetect);

            sdkOptions.OAuth!.ClientSecret.Should().Be("来自环境变量");
        }
        finally
        {
            Environment.SetEnvironmentVariable(VariableName, null);
        }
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
    public void Create_http协议不受支持_抛出McpException而不是裸异常()
    {
        var factory = new SdkMcpTransportFactory();

        var act = () => factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = "http",
            Url = "ftp://example.com/mcp",
        });

        // 必须是 McpException：注册表按服务器逐个降级，只认这一种异常。
        var exception = act.Should().Throw<McpException>().Which;
        exception.Message.Should().Contain("只允许 http 与 https");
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
    public void Create_配置了握手超时_超时值真正传给客户端()
    {
        // 握手超时若不显式传入就会退回 SDK 默认值（60 秒），
        // 配置里的 TimeoutSeconds 等于形同虚设。
        var factory = new SdkMcpClientFactory();

        var client = factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = "http",
            Url = "https://example.com/mcp",
            TimeoutSeconds = 12,
        });

        client.InitializationTimeout.Should().Be(TimeSpan.FromSeconds(12));
    }

    [Fact]
    public void Create_未配置握手超时_取SDK默认值而不是零()
    {
        var factory = new SdkMcpClientFactory();

        var client = factory.Create(new McpServerOptions
        {
            Name = "demo",
            Transport = "http",
            Url = "https://example.com/mcp",
        });

        client.InitializationTimeout.Should().Be(TimeSpan.FromSeconds(30));
    }
}
