using ReActAgent.Tools.BuiltIn;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tests.Tools;

public sealed class HttpToolTests
{
    [Fact]
    public async Task ExecuteAsync_域名不在白名单_被拒绝()
    {
        var tool = new HttpTool(new ToolOptions());

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("白名单");
    }

    [Fact]
    public async Task ExecuteAsync_使用非http协议_被拒绝()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var tool = new HttpTool(options);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"file:///etc/passwd"}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_使用写操作方法_被拒绝()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var tool = new HttpTool(options);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com","method":"DELETE"}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_URL非法_被拒绝()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var tool = new HttpTool(options);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"不是URL"}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }
}
