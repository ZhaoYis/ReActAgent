using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using ReActAgent.HttpApi.Options;
using Swashbuckle.AspNetCore.Swagger;
using Swashbuckle.AspNetCore.SwaggerGen;
using Swashbuckle.AspNetCore.SwaggerUI;

namespace ReActAgent.HttpApi.Swagger;

/// <summary>
/// 提供 Swagger 文档与 UI 的装配入口。
/// </summary>
public static class SwaggerExtensions
{
    /// <summary>
    /// 注册 Swagger 文档生成器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置来源；用于读取 <c>Swagger</c> 配置节。</param>
    /// <param name="defaultEnabled">配置未显式给出 <c>Swagger:Enabled</c> 时的启用状态。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// 文档生成器始终注册，是否对外提供文档由 <see cref="UseReActSwaggerUi"/> 按开关决定。
    /// </remarks>
    public static IServiceCollection AddReActSwagger(
        this IServiceCollection services,
        IConfiguration configuration,
        bool defaultEnabled = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var resolved = ResolveOptions(configuration, defaultEnabled);

        // 全名指定 Options 工厂：本命名空间下已有 Options 目录，
        // 简写会与 Swashbuckle 的 SwaggerOptions 一并产生歧义。
        services.AddSingleton<IOptions<ApiSwaggerOptions>>(Microsoft.Extensions.Options.Options.Create(resolved));

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = resolved.DocumentTitle,
                Version = resolved.DocumentVersion,
                Description = resolved.DocumentDescription,
            });

            IncludeXmlComments(options);
        });

        return services;
    }

    /// <summary>
    /// 按开关挂载 Swagger 文档与 UI。
    /// </summary>
    /// <param name="app">应用实例。</param>
    /// <returns>同一应用实例，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 未启用时不挂载任何中间件：文档地址返回 404，而不是暴露一个空页面。
    /// </remarks>
    public static WebApplication UseReActSwaggerUi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = app.Services.GetRequiredService<IOptions<ApiSwaggerOptions>>().Value;

        if (!options.Enabled)
        {
            // 未启用时说明开启方式：否则调用方只会看到 404 而不知原因。
            var logger = app.Services.GetService<ILoggerFactory>()?.CreateLogger(typeof(SwaggerExtensions));

            logger?.LogInformation(
                "Swagger 未挂载：文档与 UI 地址返回 404。把运行环境设为 Development 或配置 Swagger:Enabled=true 即可开启。");

            return app;
        }

        app.UseSwagger();

        app.UseSwaggerUI(ui =>
        {
            ui.DocumentTitle = options.DocumentTitle;
            ui.SwaggerEndpoint("/swagger/v1/swagger.json", options.DocumentVersion);
        });

        return app;
    }

    /// <summary>
    /// 按配置解析 Swagger 选项。
    /// </summary>
    /// <param name="configuration">配置来源。</param>
    /// <param name="defaultEnabled">配置未显式给出启用开关时的启用状态。</param>
    /// <returns>解析后的选项。</returns>
    private static ApiSwaggerOptions ResolveOptions(IConfiguration configuration, bool defaultEnabled)
    {
        var options = new ApiSwaggerOptions();

        configuration.GetSection(ApiSwaggerOptions.SectionName).Bind(options);

        // 配置未显式给出 Enabled 时才回落到调用方给定的默认值。
        if (!configuration.GetValue<bool?>($"{ApiSwaggerOptions.SectionName}:Enabled").HasValue)
        {
            options.Enabled = defaultEnabled;
        }

        return options;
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
