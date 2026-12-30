namespace ReActAgent.Tests.HttpApi;

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ReActAgent.Core.Sessions;
using ReActAgent.HttpApi.Contracts;
using Fakes;
using ReActAgent.Tools.BuiltIn;

/// <summary>
/// 验证对话控制器：同步响应、失败语义与 SSE 流。
/// </summary>
public sealed class ChatControllerTests
{
    [Fact]
    public async Task ChatStreamAsync_交互挂起后提交决策_恢复会话并返回完成事件()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("ask_user", """{"question":"选择方案","options":["A","B"]}""", "call_api_choice");
        model.EnqueueText("已按方案 A 继续。");
        // 默认内存存储不跨请求共享会话；跨请求恢复要由测试提供一份共享存储。
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        await using var host = await ApiTestHost.StartAsync(model, tools: [new AskUserTool()], sessionStore: store);

        var first = await host.Client.PostAsync(
            "/chat/stream",
            new StringContent("""{"input":"开始"}""", Encoding.UTF8, "application/json"));
        var firstBody = await first.Content.ReadAsStringAsync();
        var firstDone = JsonDocument.Parse(ExtractDoneData(firstBody)).RootElement;
        var interaction = firstDone.GetProperty("pendingInteraction");
        var sessionId = firstDone.GetProperty("sessionId").GetString();

        interaction.GetProperty("kind").GetString().Should().Be("Choice");
        var second = await host.Client.PostAsync(
            "/chat/stream",
            new StringContent(
                JsonSerializer.Serialize(new
                {
                    sessionId,
                    interactionId = interaction.GetProperty("id").GetString(),
                    decision = "A"
                }),
                Encoding.UTF8,
                "application/json"));
        var secondBody = await second.Content.ReadAsStringAsync();
        var secondDone = JsonDocument.Parse(ExtractDoneData(secondBody)).RootElement;

        secondDone.GetProperty("state").GetString().Should().Be("completed");
        secondDone.GetProperty("content").GetString().Should().Be("已按方案 A 继续。");
    }

    [Fact]
    public async Task ChatAsync_正常输入_返回最终答案()
    {
        await using var host = await ApiTestHost.StartAsync(Scripted("最终答案"));

        var response = await host.Client.PostAsJsonAsync("/chat", new { input = "问题" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<ChatResponseDto>();

        body.Should().NotBeNull();
        body!.Content.Should().Be("最终答案");
    }

    [Fact]
    public async Task ChatAsync_输入为空_返回400()
    {
        await using var host = await ApiTestHost.StartAsync(Scripted("最终答案"));

        var response = await host.Client.PostAsJsonAsync("/chat", new { input = "  " });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChatAsync_请求体缺失_返回400()
    {
        await using var host = await ApiTestHost.StartAsync(Scripted("最终答案"));

        var response = await host.Client.PostAsync(
            "/chat",
            new StringContent(string.Empty, Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChatAsync_模型失败_返回502而不是空成功()
    {
        var failing = new ScriptedChatModel();
        failing.EnqueueException(new InvalidOperationException("模型不可用"));

        await using var host = await ApiTestHost.StartAsync(failing);

        var response = await host.Client.PostAsJsonAsync("/chat", new { input = "问题" });

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        (await response.Content.ReadAsStringAsync()).Should().Contain("模型不可用");
    }

    [Fact]
    public async Task ChatAsync_响应体_不写出空字段()
    {
        await using var host = await ApiTestHost.StartAsync(Scripted("最终答案"));

        var response = await host.Client.PostAsJsonAsync("/chat", new { input = "问题" });

        var body = await response.Content.ReadAsStringAsync();

        body.Should().NotContain("sessionId");
        body.Should().NotContain("pendingQuestion");
    }

    [Fact]
    public async Task ChatAsync_与流式结束事件_字段形态一致()
    {
        // 同一模型替身要供两次请求使用：先同步、后流式。
        var model = new ScriptedChatModel();
        model.EnqueueText("最终答案");
        model.EnqueueText("最终答案");

        await using var host = await ApiTestHost.StartAsync(model);

        var sync = await host.Client.PostAsJsonAsync("/chat", new { input = "问题" });
        var stream = await host.Client.PostAsync(
            "/chat/stream",
            new StringContent("""{"input":"问题"}""", Encoding.UTF8, "application/json"));

        var syncJson = await sync.Content.ReadAsStringAsync();
        var doneJson = ExtractDoneData(await stream.Content.ReadAsStringAsync());

        using var syncDocument = JsonDocument.Parse(syncJson);
        using var doneDocument = JsonDocument.Parse(doneJson);

        JsonElement.DeepEquals(syncDocument.RootElement, doneDocument.RootElement).Should().BeTrue();
    }

    [Fact]
    public async Task ChatStreamAsync_正常输入_推送增量与结束事件()
    {
        await using var host = await ApiTestHost.StartAsync(Scripted("最终答案"));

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
    public async Task ChatStreamAsync_输入为空_返回400()
    {
        await using var host = await ApiTestHost.StartAsync(Scripted("最终答案"));

        var response = await host.Client.PostAsync(
            "/chat/stream",
            new StringContent("""{"input":" "}""", Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// 构造只返回固定回答的模型替身。
    /// </summary>
    /// <param name="answer">模型返回的固定回答。</param>
    /// <returns>模型替身。</returns>
    private static ScriptedChatModel Scripted(string answer)
    {
        var model = new ScriptedChatModel();
        model.EnqueueText(answer);

        return model;
    }

    /// <summary>
    /// 从 SSE 文本中取出结束事件的数据。
    /// </summary>
    /// <param name="stream">SSE 响应文本。</param>
    /// <returns>结束事件的 JSON 数据。</returns>
    private static string ExtractDoneData(string stream)
    {
        var lines = stream.Split('\n');
        var index = Array.FindIndex(lines, line => line.StartsWith("event: done", StringComparison.Ordinal));

        index.Should().BeGreaterThan(0);

        return lines[index + 1]["data: ".Length..];
    }
}
