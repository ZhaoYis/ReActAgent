using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

        // 每个工具都是独立的服务：依赖由容器注入，注册表只负责按配置筛选。
        // 工具以 ITool 注册，工具集合由容器组装；工具是否进入清单
        // 由工具自身的 IToolAvailability 声明。
        services.AddSingleton<ITool, CalculatorTool>();
        services.AddSingleton<ITool, DateTimeTool>();
        services.AddSingleton<ITool, ReadFileTool>();
        services.AddSingleton<ITool, WriteFileTool>();
        services.AddSingleton<ITool, ListDirectoryTool>();
        services.AddSingleton<ITool, HttpTool>();
        services.AddSingleton<ITool, WebSearchTool>();
        services.AddSingleton<ITool, AskUserTool>();
        services.AddSingleton<ITool, GetJobStatusTool>();
        services.AddSingleton<ITool, ShellTool>();

        // 注册表由容器构造：候选工具集合来自容器，筛选规则由工具自身声明。
        services.AddSingleton<ToolRegistry>();

        // 注册表以"来源"端口暴露：组合注册表由容器直接构造，
        // 不必在装配处手工 new 组合层。
        // 这里用 Add 而非 TryAdd：同一服务类型下要容纳多个来源，
        // TryAdd 只认服务类型，第二个来源会被静默丢弃。
        services.AddSingleton<ISubToolRegistry>(provider => provider.GetRequiredService<ToolRegistry>());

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

        services.TryAddSingleton<FileSystemSkillProvider>();
        services.TryAddSingleton<LoadSkillTool>();

        services.TryAddSingleton<ISkillProvider>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<SkillOptions>>().Value;

            // 未启用时直接返回空来源：既不扫描文件系统，也不向模型暴露技能。
            return options.Enabled
                ? provider.GetRequiredService<FileSystemSkillProvider>()
                : EmptySkillProvider.Instance;
        });

        services.TryAddSingleton<SkillToolRegistry>();

        // 技能工具是可被子代理共享的来源：子代理同样能加载技能。
        services.AddSingleton<ISubToolRegistry>(provider => provider.GetRequiredService<SkillToolRegistry>());

        return services;
    }
}
