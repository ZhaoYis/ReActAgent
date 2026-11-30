using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Tools.BuiltIn;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tools.Extensions;

/// <summary>
/// 提供工具层的依赖注入装配入口。
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// 注册工具注册表与内置工具集。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">用于配置 <see cref="ToolOptions"/> 的委托。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// Shell 工具只有在 <see cref="ToolOptions.EnableShellTool"/> 为 <see langword="true"/> 时才会被注册。
    /// </remarks>
    public static IServiceCollection AddBuiltInTools(
        this IServiceCollection services,
        Action<ToolOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<ToolOptions>()
            .Configure(options => configure?.Invoke(options));

        // 具体类型单独注册，便于与其它工具来源组合成 CompositeToolRegistry。
        services.TryAddSingleton<ToolRegistry>(provider =>
        {
            ToolOptions options = provider.GetRequiredService<IOptions<ToolOptions>>().Value;
            var registry = new ToolRegistry();

            registry.Register(new CalculatorTool());
            registry.Register(new DateTimeTool());
            registry.Register(new ReadFileTool(options));
            registry.Register(new WriteFileTool(options));
            registry.Register(new ListDirectoryTool(options));
            registry.Register(new HttpTool(options));

            if (options.EnableShellTool)
            {
                registry.Register(new ShellTool(options));
            }

            return registry;
        });

        services.TryAddSingleton<IToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());

        return services;
    }
}
