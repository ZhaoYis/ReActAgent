using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using Swashbuckle.AspNetCore.SwaggerGen;
using Swashbuckle.AspNetCore.SwaggerUI;

namespace ReActAgent.HttpApi.Swagger;

/// <summary>
/// 提供 Swagger 文档与 UI 的装配入口。
/// </summary>
/// <remarks>
/// <para><b>挂载条件：</b>仅在 Development 环境挂载。文档会暴露接口结构，
/// 非开发环境一律不挂载——文档地址返回 404，而不是暴露一个空页面。</para>
/// <para><b>文档内容：</b>标题、版本与描述在装配时写死，不走配置：
/// 它们描述的是本 API 自身的形态，不是运行参数。</para>
/// </remarks>
public static class SwaggerExtensions
{
    /// <summary>
    /// 文档标题。
    /// </summary>
    private const string DocumentTitle = "ReActAgent HTTP API";

    /// <summary>
    /// 文档中的接口版本号。
    /// </summary>
    private const string DocumentVersion = "v1";

    /// <summary>
    /// 文档描述。
    /// </summary>
    private const string DocumentDescription = "把 Agent 暴露为 HTTP + SSE 接口。";

    /// <summary>
    /// 注册 Swagger 文档生成器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// 生成器始终注册，是否对外提供文档由 <see cref="UseReActSwaggerUi"/> 按环境决定。
    /// </remarks>
    public static IServiceCollection AddReActSwagger(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = DocumentTitle,
                Version = DocumentVersion,
                Description = DocumentDescription,
            });

            IncludeXmlComments(options);
        });

        return services;
    }

    /// <summary>
    /// 在开发环境挂载 Swagger 文档与 UI。
    /// </summary>
    /// <param name="app">应用实例。</param>
    /// <returns>同一应用实例，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> 为 <see langword="null"/> 时抛出。</exception>
    public static WebApplication UseReActSwaggerUi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var logger = app.Services.GetService<ILoggerFactory>()?.CreateLogger(typeof(SwaggerExtensions));

        if (!app.Environment.IsDevelopment())
        {
            // 未挂载时说明原因：否则调用方只会看到 404 而不知原因。
            logger?.LogInformation(
                "Swagger 未挂载：仅在 Development 环境提供文档与 UI。当前环境：{Environment}。",
                app.Environment.EnvironmentName);

            return app;
        }

        if (app.Services.GetService<ISwaggerProvider>() is null)
        {
            logger?.LogWarning("未注册 Swagger 文档生成器：宿主需先调用 AddReActSwagger()。");

            return app;
        }

        app.UseSwagger();

        app.UseSwaggerUI(ui =>
        {
            ui.DocumentTitle = DocumentTitle;
            ui.SwaggerEndpoint("/swagger/v1/swagger.json", DocumentVersion);
        });

        return app;
    }

    /// <summary>
    /// 把本程序集的 XML 注释纳入 OpenAPI 文档。
    /// </summary>
    /// <param name="options">Swagger 生成选项。</param>
    /// <remarks>
    /// 注释文件不存在时跳过：没有文档注释的端点仍会出现在文档里，只是缺少说明。
    /// </remarks>
    private static void IncludeXmlComments(SwaggerGenOptions options)
    {
        var fileName = $"{typeof(SwaggerExtensions).Assembly.GetName().Name}.xml";
        var path = Path.Combine(AppContext.BaseDirectory, fileName);

        if (File.Exists(path))
        {
            options.IncludeXmlComments(path);
        }
    }
}
