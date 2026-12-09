namespace ReActAgent.Tests.Hosting;

using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Extensions;
using ReActAgent.Hosting;
using ReActAgent.Tests.Fakes;
using ReActAgent.Tools;

/// <summary>
/// 验证服务化宿主：SSE 帧格式与 HTTP 端点行为。
/// </summary>
public sealed class HostingEndpointTests
{
    [Fact]
    public void Format_事件名与数据_组成标准SSE帧()
    {
        var frame = SseEventFormatter.Format("delta", "{\"text\":\"你好\"}");

        frame.Should().Be("event: delta\ndata: {\"text\":\"你好\"}\n\n");
    }

    [Fact]
    public void Delta_内容增量_载荷为text字段()
    {
        var payload = SseEventFormatter.Delta("片段").Data;

        payload.Should().Contain("\"text\":\"片段\"");
        payload.Should().Contain("片段");
    }

    [Fact]
    public void Event_轨迹事件_包含事件类型与名称()
    {
        var payload = SseEventFormatter.Event(new TraceEvent
        {
            Type = TraceEventType.ToolCall,
            Name = "echo",
            Timestamp = DateTimeOffset.UtcNow,
        }).Data;

        payload.Should().Contain("echo");
        payload.Should().Contain("ToolCall");
    }

    [Fact]
    public void Event_轨迹事件_包含执行体名称()
    {
        // 整个事件被序列化，来源名自动随帧下发。
        var payload = SseEventFormatter.Event(new TraceEvent
        {
            Type = TraceEventType.ToolCall,
            Name = "echo",
            Timestamp = DateTimeOffset.UtcNow,
            AgentName = "researcher",
        }).Data;

        payload.Should().Contain("researcher");
        payload.Should().Contain("agentName");
    }

    [Fact]
    public void Done_执行结果_携带状态与答案()
    {
        var payload = SseEventFormatter.Done(new AgentResult { Content = "答案" }).Data;

        payload.Should().Contain("答案");
        payload.Should().Contain("completed");
    }

    [Fact]
    public void ToResponse_挂起结果_状态为suspended并带出问题()
    {
        var response = SseEventFormatter.ToResponse(new AgentResult
        {
            Content = "需要确认",
            State = AgentRunState.Suspended,
            PendingQuestion = "用哪种格式？",
        });

        response.State.Should().Be("suspended");
        response.PendingQuestion.Should().Be("用哪种格式？");
    }

    [Fact]
    public async Task Chat端点_正常输入_返回最终答案()
    {
        await using var host = await StartHostAsync("最终答案");

        var response = await host.Client.PostAsJsonAsync("/chat", new { input = "问题" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<ChatResponseDto>();

        body.Should().NotBeNull();
        body!.Content.Should().Be("最终答案");
    }

    [Fact]
    public async Task Chat端点_输入为空_返回400()
    {
        await using var host = await StartHostAsync("最终答案");

        var response = await host.Client.PostAsJsonAsync("/chat", new { input = "  " });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Chat端点_模型失败_返回502而不是空成功()
    {
        var failing = new ScriptedChatModel();
        failing.EnqueueException(new InvalidOperationException("模型不可用"));

        await using var host = await StartHostAsync(failing);

        var response = await host.Client.PostAsJsonAsync("/chat", new { input = "问题" });

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        (await response.Content.ReadAsStringAsync()).Should().Contain("模型不可用");
    }

    [Fact]
    public async Task 流式端点_返回增量与结束事件()
    {
        await using var host = await StartHostAsync("最终答案");

        var response = await host.Client.PostAsync(
            "/chat/stream",
            new StringContent("""{"input":"问题"}""", Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("text/event-stream");

        var body = await response.Content.ReadAsStringAsync();

        body.Should().Contain("event: delta");
        body.Should().Contain("event: done");
        body.Should().Contain("最终答案");
    }

    [Fact]
    public async Task 健康检查_返回存活状态()
    {
        await using var host = await StartHostAsync("最终答案");

        var response = await host.Client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("ok");
    }

    /// <summary>
    /// 启动一个只绑定本地回环地址的宿主。
    /// </summary>
    /// <param name="answer">模型返回的固定回答。</param>
    /// <returns>宿主句柄；释放时关闭应用。</returns>
    private static async Task<TestHost> StartHostAsync(string answer)
    {
        var model = new ScriptedChatModel();
        model.EnqueueText(answer);

        return await StartHostAsync(model);
    }

    /// <summary>
    /// 启动一个只绑定本地回环地址的宿主。
    /// </summary>
    /// <param name="model">模型替身。</param>
    /// <returns>宿主句柄；释放时关闭应用。</returns>
    private static async Task<TestHost> StartHostAsync(IChatModel model)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            // 内容根固定在应用目录：默认取当前工作目录，
            // 而其它用例可能临时改动进程级的工作目录，会让本用例偶发失败。
            ContentRootPath = AppContext.BaseDirectory,
        });

        // 只绑定回环地址与随机端口：不占用固定端口，也不触达外部网络。
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        builder.Services.AddSingleton(model);
        builder.Services.AddSingleton<IToolRegistry>(new ToolRegistry());
        builder.Services.AddReActAgent();
        builder.Services.AddReActHosting();

        var app = builder.Build();
        app.MapReActHosting();

        await app.StartAsync();

        var address = app.Urls.First();

        return new TestHost(app, new HttpClient { BaseAddress = new Uri(address) });
    }

    /// <summary>
    /// 测试用宿主句柄。
    /// </summary>
    /// <param name="app">应用实例。</param>
    /// <param name="client">指向该应用的客户端。</param>
    private sealed class TestHost : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly HttpClient _client;

        public TestHost(WebApplication app, HttpClient client)
        {
            _app = app;
            _client = client;
        }

        public HttpClient Client => _client;

        public async ValueTask DisposeAsync()
        {
            _client.Dispose();
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
