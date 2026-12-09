namespace ReActAgent.Tests.HttpApi;

using System.Net;
using System.Text.Json;
using ReActAgent.Tests.Fakes;

/// <summary>
/// 验证 Swagger 文档与 UI 的开关行为。
/// </summary>
public sealed class SwaggerDocumentTests
{
    [Fact]
    public async Task 文档端点_启用时_返回包含全部端点的OpenAPI文档()
    {
        await using var host = await ApiTestHost.StartAsync(
            new ScriptedChatModel(),
            new Dictionary<string, string?> { ["Swagger:Enabled"] = "true" });

        var response = await host.Client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadAsStringAsync();

        body.Should().Contain("/chat");
        body.Should().Contain("/chat/stream");
        body.Should().Contain("/health");
    }

    [Fact]
    public async Task 文档端点_启用时_声明各端点的响应类型()
    {
        await using var host = await ApiTestHost.StartAsync(
            new ScriptedChatModel(),
            new Dictionary<string, string?> { ["Swagger:Enabled"] = "true" });

        var response = await host.Client.GetAsync("/swagger/v1/swagger.json");

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var paths = document.RootElement.GetProperty("paths");

        paths.GetProperty("/chat").GetProperty("post").GetProperty("responses")
            .GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema")
            .GetProperty("$ref").GetString()
            .Should().Contain("ChatResponseDto");

        paths.GetProperty("/health").GetProperty("get").GetProperty("responses")
            .GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema")
            .GetProperty("$ref").GetString()
            .Should().Contain("HealthResponse");
    }

    [Fact]
    public async Task 文档端点_未启用时_返回404()
    {
        await using var host = await ApiTestHost.StartAsync(new ScriptedChatModel());

        var response = await host.Client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task 文档界面_启用时_可访问()
    {
        await using var host = await ApiTestHost.StartAsync(
            new ScriptedChatModel(),
            new Dictionary<string, string?> { ["Swagger:Enabled"] = "true" });

        var response = await host.Client.GetAsync("/swagger/index.html");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("swagger-ui");
    }
}
