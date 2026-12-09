using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ReActAgent.Core;
using ReActAgent.Core.Extensions;
using ReActAgent.HttpApi.Extensions;
using ReActAgent.HttpApi.Swagger;
using ReActAgent.OpenAI;
using ReActAgent.OpenAI.Extensions;
using ReActAgent.Tools;
using ReActAgent.Tools.Extensions;
using ReActAgent.Tools.Options;

namespace ReActAgent.Hosting;

/// <summary>
/// 服务化宿主的进程入口。
/// </summary>
/// <remarks>
/// 只负责装配与启动：HTTP 接口定义在 <c>ReActAgent.HttpApi</c>，
/// 真正的能力都在库层，宿主可按自己的需要替换控制器或改用其它部署形态。
/// </remarks>
internal static class Program
{
    /// <summary>
    /// 程序入口。
    /// </summary>
    /// <param name="args">命令行参数；当前仅支持 <c>--urls</c>。</param>
    /// <returns>进程退出码。</returns>
    private static async Task<int> Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,

            // 内容根固定为程序目录：配置文件随构建复制到该目录。
            // 不这样做的话，内容根会落在启动时的当前工作目录——
            // 从仓库根执行 dotnet run --project 时，配置文件根本读不到。
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Configuration.AddEnvironmentVariables();

        builder.Services.AddOpenAiChatModel(options =>
        {
            builder.Configuration.GetSection(OpenAiOptions.SectionName).Bind(options);

            var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            var baseUrl = Environment.GetEnvironmentVariable("OPENAI_BASE_URL");
            var model = Environment.GetEnvironmentVariable("OPENAI_MODEL");

            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                options.ApiKey = apiKey;
            }

            if (!string.IsNullOrWhiteSpace(baseUrl))
            {
                options.BaseUrl = baseUrl;
            }

            if (!string.IsNullOrWhiteSpace(model))
            {
                options.Model = model;
            }
        });

        builder.Services.AddBuiltInTools(options =>
        {
            builder.Configuration.GetSection(ToolOptions.SectionName).Bind(options);
        });

        builder.Services.AddReActAgent(options =>
            builder.Configuration.GetSection(AgentOptions.SectionName).Bind(options));

        builder.Services.AddReActHttpApi();

        // Swagger 默认关闭：开发环境默认开启，其余环境需显式配置 Swagger:Enabled。
        builder.Services.AddReActSwagger(builder.Configuration, builder.Environment.IsDevelopment());

        var app = builder.Build();

        app.UseReActSwaggerUi();
        app.MapReActHttpApi();

        await app.RunAsync().ConfigureAwait(false);

        return 0;
    }
}
