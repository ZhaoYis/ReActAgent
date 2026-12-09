namespace ReActAgent.Tests.HttpApi;

using System.Net;
using System.Net.Http.Json;
using ReActAgent.HttpApi.Contracts;
using ReActAgent.Tests.Fakes;

/// <summary>
/// 验证存活检查控制器。
/// </summary>
public sealed class HealthControllerTests
{
    [Fact]
    public async Task Get_返回存活状态()
    {
        await using var host = await ApiTestHost.StartAsync(new ScriptedChatModel());

        var response = await host.Client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();

        body.Should().NotBeNull();
        body!.Status.Should().Be("ok");
    }
}
