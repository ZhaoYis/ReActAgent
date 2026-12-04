namespace ReActAgent.Tests.Tools;

using System.Text;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tests.Fakes;
using ReActAgent.Tools.BuiltIn;
using ReActAgent.Tools.Options;

/// <summary>
/// 验证搜索工具：域名白名单、结果解析与失败降级。
/// </summary>
public sealed class WebSearchToolTests
{
    [Fact]
    public async Task ExecuteAsync_端点在白名单内_返回格式化结果()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""
            {"results":[{"title":"标题一","url":"https://example.com/1","content":"摘要一"},
                        {"title":"标题二","url":"https://example.com/2","content":"摘要二"}]}
            """);

        using var client = new HttpClient(handler);
        var tool = CreateTool(client, "https://search.example.com/search");

        var result = await tool.ExecuteAsync(Call("ReAct"));

        result.Content.Should().Contain("标题一").And.Contain("https://example.com/1").And.Contain("摘要二");
        handler.Requests[0].RequestUri!.Query.Should().Contain("q=ReAct");
    }

    [Fact]
    public async Task ExecuteAsync_域名不在白名单_请求被拒绝()
    {
        var handler = new StubHttpMessageHandler();
        using var client = new HttpClient(handler);
        var tool = CreateTool(client, "https://evil.example.net/search");

        var act = async () => await tool.ExecuteAsync(Call("ReAct"));

        await act.Should().ThrowAsync<ToolExecutionException>().WithMessage("*白名单*");
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_查询为空_抛出工具执行异常()
    {
        var handler = new StubHttpMessageHandler();
        using var client = new HttpClient(handler);
        var tool = CreateTool(client, "https://search.example.com/search");

        var act = async () => await tool.ExecuteAsync(
            new ToolCall { Id = "c1", FunctionName = "web_search", ArgumentsJson = """{"query":"  "}""" });

        await act.Should().ThrowAsync<ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_没有结果_返回明确提示()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""{"results":[]}""");

        using var client = new HttpClient(handler);
        var tool = CreateTool(client, "https://search.example.com/search");

        var result = await tool.ExecuteAsync(Call("ReAct"));

        result.Content.Should().Contain("没有找到");
    }

    [Fact]
    public async Task ExecuteAsync_响应不是JSON_抛出工具执行异常()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueText("这不是 JSON");

        using var client = new HttpClient(handler);
        var tool = CreateTool(client, "https://search.example.com/search");

        var act = async () => await tool.ExecuteAsync(Call("ReAct"));

        await act.Should().ThrowAsync<ToolExecutionException>().WithMessage("*无法解析*");
    }

    [Fact]
    public async Task ExecuteAsync_配置了凭据_请求带上请求头()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""{"results":[]}""");

        using var client = new HttpClient(handler);

        var options = CreateOptions("https://search.example.com/search");
        options.SearchApiKey = "secret-value";
        options.SearchApiKeyHeader = "Authorization";
        options.SearchApiKeyPrefix = "Bearer ";

        var tool = new WebSearchTool(options, client);

        await tool.ExecuteAsync(Call("ReAct"));

        handler.Requests[0].Headers.GetValues("Authorization").Should().ContainSingle()
            .Which.Should().Be("Bearer secret-value");
    }

    [Fact]
    public void 解析器_兼容多种包裹与字段名()
    {
        var results = SearchResponseParser.Parse(
            """{"data":[{"name":"名称","link":"https://example.com","snippet":"摘要"}]}""",
            5);

        results.Should().ContainSingle();
        results[0].Title.Should().Be("名称");
        results[0].Url.Should().Be("https://example.com");
        results[0].Snippet.Should().Be("摘要");
    }

    [Fact]
    public void 解析器_超过上限_只返回指定条数()
    {
        var json = """
            {"results":[{"title":"一","url":"https://a"},{"title":"二","url":"https://b"},{"title":"三","url":"https://c"}]}
            """;

        SearchResponseParser.Parse(json, 2).Should().HaveCount(2);
    }

    [Fact]
    public void 解析器_缺少标题与链接的条目被跳过()
    {
        var json = """{"results":[{"content":"只有摘要"},{"title":"标题","url":"https://example.com"}]}""";

        var results = SearchResponseParser.Parse(json, 5);

        results.Should().ContainSingle();
        results[0].Title.Should().Be("标题");
    }

    /// <summary>
    /// 构造一次搜索调用。
    /// </summary>
    /// <param name="query">查询关键词。</param>
    /// <returns>工具调用。</returns>
    private static ToolCall Call(string query) => new()
    {
        Id = "c1",
        FunctionName = "web_search",
        ArgumentsJson = $"{{\"query\":\"{query}\"}}",
    };

    /// <summary>
    /// 构造带白名单的工具配置。
    /// </summary>
    /// <param name="endpoint">搜索端点。</param>
    /// <returns>工具配置。</returns>
    private static ToolOptions CreateOptions(string endpoint)
    {
        var options = new ToolOptions { SearchEndpoint = endpoint };
        options.AllowedHosts.Add("search.example.com");

        return options;
    }

    /// <summary>
    /// 构造被测工具。
    /// </summary>
    /// <param name="client">HTTP 客户端。</param>
    /// <param name="endpoint">搜索端点。</param>
    /// <returns>工具实例。</returns>
    private static WebSearchTool CreateTool(HttpClient client, string endpoint) =>
        new(CreateOptions(endpoint), client);
}
