namespace ReActAgent.Tests.HttpApi;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Abstractions;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Sessions;
using ReActAgent.HttpApi.Extensions;
using ReActAgent.HttpApi.Swagger;
using ReActAgent.Tools;

/// <summary>
/// 启动一个只绑定本地回环地址的 API 测试宿主。
/// </summary>
/// <remarks>
/// 控制器行为需要真实的 HTTP 往返，单元测试无法覆盖路由绑定与内容协商。
/// </remarks>
internal sealed class ApiTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly HttpClient _client;

    private ApiTestHost(WebApplication app, HttpClient client)
    {
        _app = app;
        _client = client;
    }

    /// <summary>
    /// 获取指向该应用的客户端。
    /// </summary>
    public HttpClient Client => _client;

    /// <summary>
    /// 启动测试宿主。
    /// </summary>
    /// <param name="model">模型替身。</param>
    /// <param name="environmentName">运行环境名；Swagger 只在 Development 环境挂载。</param>
    /// <param name="tools">可选的工具集合；为 <see langword="null"/> 时不注册工具。</param>
    /// <param name="sessionStore">可选的共享会话存储；为 <see langword="null"/> 时使用容器默认存储。</param>
    /// <returns>宿主句柄；释放时关闭应用。</returns>
    public static async Task<ApiTestHost> StartAsync(
        IChatModel model,
        string? environmentName = null,
        IEnumerable<ITool>? tools = null,
        ISessionStore? sessionStore = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            // 内容根固定在应用目录：默认取当前工作目录，
            // 而其它用例可能临时改动进程级的工作目录，会让本用例偶发失败。
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = environmentName ?? Environments.Development
        });

        // 只绑定回环地址与随机端口：不占用固定端口，也不触达外部网络。
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        builder.Services.AddSingleton(model);
        var toolRegistry = new ToolRegistry();
        toolRegistry.RegisterRange(tools ?? []);
        builder.Services.AddSingleton<IToolRegistry>(toolRegistry);
        if (sessionStore is not null)
        {
            // 先登记共享存储：工厂按登记顺序挑选，后续请求才能读到上一请求写入的会话。
            builder.Services.AddSingleton(sessionStore);
        }

        builder.Services.AddReActAgent();
        builder.Services.AddReActHttpApi();
        builder.Services.AddReActSwagger();

        var app = builder.Build();
        app.UseReActSwaggerUi();
        app.MapReActHttpApi();

        await app.StartAsync();

        var address = app.Urls.First();

        return new ApiTestHost(app, new HttpClient { BaseAddress = new Uri(address) });
    }

    /// <summary>
    /// 关闭应用并释放客户端。
    /// </summary>
    /// <returns>表示异步操作的任务。</returns>
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
