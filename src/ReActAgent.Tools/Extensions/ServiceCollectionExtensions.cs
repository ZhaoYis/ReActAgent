using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Tools.BuiltIn;
using ReActAgent.Tools.Options;
using ReActAgent.Tools.Skills;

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

            // SQL 工具只在宿主提供了只读执行器时注册：
            // 没有执行器就没有"能连哪个库"的答案。
            var sqlExecutor = provider.GetService<ISqlQueryExecutor>();

            if (sqlExecutor is not null)
            {
                registry.Register(new SqlQueryTool(sqlExecutor));
            }

            if (!string.IsNullOrWhiteSpace(options.SearchEndpoint))
            {
                // 搜索端点必须命中域名白名单：白名单为空时工具不注册。
                if (options.AllowedHosts.Count > 0)
                {
                    registry.Register(new WebSearchTool(
                        options,
                        new HttpClient { Timeout = Timeout.InfiniteTimeSpan }));
                }
            }

            if (options.EnableAskUserTool)
            {
                registry.Register(new AskUserTool());
            }

            var jobs = provider.GetService<IJobRegistry>();

            if (jobs is not null)
            {
                registry.Register(new GetJobStatusTool(jobs));
            }

            if (options.EnableShellTool)
            {
                // 任务登记表用于 Shell 工具的后台执行；没有它时后台模式不可用。
                registry.Register(new ShellTool(options, provider.GetService<IJobRegistry>()));
            }

            return registry;
        });

        services.TryAddSingleton<IToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());

        return services;
    }

    /// <summary>
    /// 注册技能支持：技能来源与承载技能工具的注册表。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">用于配置 <see cref="SkillOptions"/> 的委托。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// <para>技能未启用时，<see cref="ISkillProvider"/> 返回空清单，
    /// <see cref="SkillToolRegistry"/> 为空注册表——模型看不到任何技能工具，
    /// 提示词也不会出现技能清单。</para>
    /// <para>技能来源在首次解析时扫描目录并缓存，因此目录内容在进程生命周期内不变。</para>
    /// </remarks>
    public static IServiceCollection AddSkills(
        this IServiceCollection services,
        Action<SkillOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<SkillOptions>()
            .Configure(options => configure?.Invoke(options));

        services.TryAddSingleton<ISkillProvider>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<SkillOptions>>().Value;

            // 未启用时直接返回空来源：既不扫描文件系统，也不向模型暴露技能。
            if (!options.Enabled)
            {
                return EmptySkillProvider.Instance;
            }

            var logger = provider.GetService<ILoggerFactory>()?.CreateLogger<FileSystemSkillProvider>();
            return new FileSystemSkillProvider(options, logger);
        });

        services.TryAddSingleton<SkillToolRegistry>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<SkillOptions>>().Value;

            if (!options.Enabled)
            {
                return SkillToolRegistry.Empty();
            }

            var skills = provider.GetRequiredService<ISkillProvider>();
            return new SkillToolRegistry([new LoadSkillTool(skills, options)]);
        });

        return services;
    }
}
