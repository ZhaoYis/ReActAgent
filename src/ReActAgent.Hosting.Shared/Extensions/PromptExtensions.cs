using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReActAgent.Abstractions;
using ReActAgent.Core.Prompting;

namespace ReActAgent.Hosting.Shared.Extensions;

/// <summary>
/// 提供提示词构建器的装配入口。
/// </summary>
internal static class PromptExtensions
{
    /// <summary>
    /// 注册带技能清单的提示词构建器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 技能未启用时技能来源返回空清单，构建器输出的提示词与基础构建器逐字节相同，
    /// 因此这里不必按配置切换实现。
    /// </remarks>
    public static IServiceCollection AddSkillAwarePromptBuilder(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Replace(ServiceDescriptor.Singleton<IPromptBuilder, SkillAwarePromptBuilder>());

        return services;
    }
}
