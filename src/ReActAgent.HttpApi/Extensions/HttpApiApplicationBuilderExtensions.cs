using Microsoft.AspNetCore.Builder;

namespace ReActAgent.HttpApi.Extensions;

/// <summary>
/// 提供 HTTP API 层的路由映射入口。
/// </summary>
public static class HttpApiApplicationBuilderExtensions
{
    /// <summary>
    /// 把 API 控制器映射到应用上。
    /// </summary>
    /// <param name="app">应用实例。</param>
    /// <returns>同一应用实例，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> 为 <see langword="null"/> 时抛出。</exception>
    public static WebApplication MapReActHttpApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapControllers();

        return app;
    }
}
