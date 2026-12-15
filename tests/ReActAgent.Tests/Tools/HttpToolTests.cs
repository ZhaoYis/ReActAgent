using ReActAgent.Tools.BuiltIn;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tests.Tools;

public sealed class HttpToolTests
{
    [Fact]
    public async Task ExecuteAsync_域名不在白名单_被拒绝()
    {
        var tool = new HttpTool(Options.Create(new ToolOptions()));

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

        var tool = new HttpTool(Options.Create(options));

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

        var tool = new HttpTool(Options.Create(options));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com","method":"DELETE"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("不在允许列表内");
    }

    [Fact]
    public async Task ExecuteAsync_URL非法_被拒绝()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var tool = new HttpTool(Options.Create(options));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"不是URL"}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_默认配置使用POST_被拒绝()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var handler = new StubHttpMessageHandler().EnqueueText("ok");
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/api","method":"POST"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("POST");
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_白名单含POST_请求体被发送()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");
        options.AllowedMethods.Add("POST");

        var handler = new StubHttpMessageHandler().EnqueueText("已创建");
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/api","method":"POST","body":"{\"name\":\"test\"}"}""",
        });

        result.Content.Should().Contain("已创建");
        handler.Requests.Should().HaveCount(1);
        handler.Requests[0].Method.Should().Be(HttpMethod.Post);
        handler.RequestBodies[0].Should().Contain("name");
    }

    [Fact]
    public async Task ExecuteAsync_白名单含POST_自定义请求头被发送()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");
        options.AllowedMethods.Add("POST");

        var handler = new StubHttpMessageHandler().EnqueueText("ok");
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/api","method":"POST","headersJson":"{\"X-Token\":\"abc\"}"}""",
        });

        handler.Requests[0].Headers.GetValues("X-Token").Should().ContainSingle().Which.Should().Be("abc");
    }

    [Fact]
    public async Task ExecuteAsync_白名单含POST但未提供请求体_不发送请求体()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");
        options.AllowedMethods.Add("POST");

        var handler = new StubHttpMessageHandler().EnqueueText("ok");
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/api","method":"POST"}""",
        });

        handler.Requests[0].Content.Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_只读方法携带请求体_不发送请求体()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var handler = new StubHttpMessageHandler().EnqueueText("ok");
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/api","body":"不该发送"}""",
        });

        handler.Requests[0].Method.Should().Be(HttpMethod.Get);
        handler.Requests[0].Content.Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_响应体超长_被截断并标注原始长度()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");
        options.MaxHttpResponseChars = 10;

        var handler = new StubHttpMessageHandler().EnqueueText(new string('x', 100));
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com"}""",
        });

        result.Content.Should().Contain("响应已截断");
        result.Content.Should().Contain("100");
    }

    [Fact]
    public async Task ExecuteAsync_请求头不是合法JSON_被拒绝()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var handler = new StubHttpMessageHandler().EnqueueText("ok");
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com","headersJson":"不是JSON"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("JSON");
    }

    [Fact]
    public async Task ExecuteAsync_请求头不是JSON对象_被拒绝()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var handler = new StubHttpMessageHandler().EnqueueText("ok");
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com","headersJson":"[1,2,3]"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("JSON 对象");
    }

    [Fact]
    public async Task ExecuteAsync_服务端返回错误状态_结果中包含状态码()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var handler = new StubHttpMessageHandler().EnqueueText("不存在", System.Net.HttpStatusCode.NotFound);
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/missing"}""",
        });

        result.Content.Should().Contain("404");
    }

    [Fact]
    public async Task ExecuteAsync_网络异常_抛出工具执行异常()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var handler = new StubHttpMessageHandler()
            .Enqueue(_ => throw new HttpRequestException("连接被重置"));
        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("请求失败");
    }

    [Fact]
    public void 构造_参数为null_抛出ArgumentNullException()
    {
        var act = () => new HttpTool(null!);

        act.Should().Throw<ArgumentNullException>();

        var clientAct = () => new HttpTool(Options.Create(new ToolOptions()), null!);
        clientAct.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void 共享客户端_不自动跟随重定向()
    {
        // 自动跟随会绕过逐跳执行的域名白名单校验：白名单内站点就能把请求引到白名单之外。
        HttpTool.SharedClientAutoRedirects.Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteAsync_重定向到白名单之外的域名_被拒绝()
    {
        // 自动跟随重定向会让白名单内站点把请求引到白名单之外，
        // 因此每一跳都必须重新校验域名白名单。
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var handler = new StubHttpMessageHandler().Enqueue(_ =>
        {
            var response = new HttpResponseMessage(System.Net.HttpStatusCode.Redirect);
            response.Headers.Location = new Uri("https://evil.example.org/steal");
            return response;
        });

        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/redirect"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("evil.example.org");
        handler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task ExecuteAsync_重定向到白名单内的域名_被跟随并返回最终响应()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var handler = new StubHttpMessageHandler()
            .Enqueue(_ =>
            {
                var response = new HttpResponseMessage(System.Net.HttpStatusCode.Redirect);
                response.Headers.Location = new Uri("https://example.com/final");
                return response;
            })
            .EnqueueText("最终内容");

        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/redirect"}""",
        });

        result.Content.Should().Contain("最终内容");
        handler.Requests.Should().HaveCount(2);
        handler.Requests[1].RequestUri.Should().Be(new Uri("https://example.com/final"));
    }

    [Fact]
    public async Task ExecuteAsync_重定向使用非http协议_被拒绝()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");

        var handler = new StubHttpMessageHandler().Enqueue(_ =>
        {
            var response = new HttpResponseMessage(System.Net.HttpStatusCode.Redirect);
            response.Headers.Location = new Uri("file:///etc/passwd");
            return response;
        });

        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/redirect"}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_303重定向_改用GET且不再发送请求体()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");
        options.AllowedMethods.Add("POST");

        var handler = new StubHttpMessageHandler()
            .Enqueue(_ =>
            {
                var response = new HttpResponseMessage(System.Net.HttpStatusCode.SeeOther);
                response.Headers.Location = new Uri("https://example.com/other");
                return response;
            })
            .EnqueueText("ok");

        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/api","method":"POST","body":"{\"name\":\"test\"}"}""",
        });

        handler.Requests[1].Method.Should().Be(HttpMethod.Get);
        handler.Requests[1].Content.Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_307重定向_保留原方法与请求体()
    {
        var options = new ToolOptions();
        options.AllowedHosts.Add("example.com");
        options.AllowedMethods.Add("POST");

        var handler = new StubHttpMessageHandler()
            .Enqueue(_ =>
            {
                var response = new HttpResponseMessage(System.Net.HttpStatusCode.TemporaryRedirect);
                response.Headers.Location = new Uri("https://example.com/other");
                return response;
            })
            .EnqueueText("ok");

        var tool = new HttpTool(Options.Create(options), new HttpClient(handler));

        await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "http_request",
            ArgumentsJson = """{"url":"https://example.com/api","method":"POST","body":"{\"name\":\"test\"}"}""",
        });

        handler.Requests[1].Method.Should().Be(HttpMethod.Post);
        handler.RequestBodies[1].Should().Contain("name");
    }
}
