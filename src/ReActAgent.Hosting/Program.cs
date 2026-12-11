using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Core.Execution;
using ReActAgent.Hosting.Shared;
using ReActAgent.HttpApi.Extensions;
using ReActAgent.HttpApi.Swagger;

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

            // 环境名由宿主显式解析：默认行为与演示宿主保持一致，
            // 否则同一份配置在两个宿主下的加载结果会不同。
            EnvironmentName = ResolveEnvironment(),
        });

        builder.Configuration.AddEnvironmentVariables();

        // MCP 的工具发现必须先建立连接，而容器解析是同步的：
        // 注册表只能在容器构建之前建好。
        using var bootstrapLoggerFactory = LoggerFactory.Create(logging =>
        {
            logging.AddConfiguration(builder.Configuration.GetSection("Logging"));
            logging.AddSimpleConsole(options =>
            {
                options.SingleLine = true;
                options.TimestampFormat = "HH:mm:ss ";
            });
        });

        // MCP 工具注册表必须在构建服务容器之前建立：
        // 工具发现需要建立连接，而容器解析是同步的。
        // 注册表由宿主持有并释放：它持有各服务器的客户端。
        await using var mcpRegistry = await builder.Services
            .AddMcpToolRegistryAsync(builder.Configuration, bootstrapLoggerFactory)
            .ConfigureAwait(false);

        // 能力装配由共用库统一完成：模型、工具来源、记忆、护栏、轨迹与配置段绑定。
        // 宿主只提供自己的差异点——HTTP 接口层。
        builder.Services.AddReActHostServices(builder.Configuration);

        builder.Services.AddReActHttpApi();
        builder.Services.AddReActSwagger();

        await using var app = builder.Build();

        LogApprovalNotice(app.Services);

        app.UseReActSwaggerUi();
        app.MapReActHttpApi();

        await app.RunAsync().ConfigureAwait(false);

        return 0;
    }

    /// <summary>
    /// 提示审批策略对工具调用的实际影响。
    /// </summary>
    /// <param name="services">服务容器。</param>
    /// <remarks>
    /// 服务宿主没有人工确认通道：配置里开着审批时，有副作用的工具会被直接拒绝，
    /// 未声明风险等级的工具（如 MCP 工具）也按有副作用处理。
    /// 这条提示必须显式给出，否则调用方只会看到"工具被拒绝"却不知道原因。
    /// </remarks>
    private static void LogApprovalNotice(IServiceProvider services)
    {
        var approval = services.GetRequiredService<IOptions<ToolApprovalOptions>>().Value;

        if (!approval.RequireApproval)
        {
            return;
        }

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("ReActAgent.Hosting");

        logger.LogWarning(
            "已启用危险操作人工确认，但服务宿主没有确认通道：有副作用的工具调用（含未声明风险等级的工具）会被直接拒绝。需要在无人值守下放行时，请把 Approval:RequireApproval 设为 false。");
    }

    /// <summary>
    /// 解析进程环境名。
    /// </summary>
    /// <returns>环境名；未显式指定时按构建类型回落。</returns>
    /// <remarks>
    /// 优先采用 ASP.NET Core 的取值顺序（<c>ASPNETCORE_ENVIRONMENT</c> 在前）。
    /// 未显式指定时，调试构建回落 Development 以加载不入库的开发机私有配置，
    /// 发布构建回落 Production，避免把开发机配置带到线上。
    /// </remarks>
    internal static string ResolveEnvironment()
    {
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");

        if (!string.IsNullOrWhiteSpace(environment))
        {
            return environment;
        }

#if DEBUG
        return "Development";
#else
        return "Production";
#endif
    }
}
