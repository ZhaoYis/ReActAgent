namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Prompting;
using ReActAgent.Tools.Skills;

/// <summary>
/// 提供提示词构建器的装配入口。
/// </summary>
/// <remarks>
/// <para><b>顺序约定：</b>用 <c>Replace</c> 覆盖默认实现，
/// 保证容器里只留一个提示词构建器。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
internal static class PromptExtensions
{
    /// <summary>
    /// 注册带技能清单的提示词构建器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 <see langword="null"/> 时抛出。</exception>
    public static IServiceCollection AddSkillAwarePromptBuilder(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // 装饰器在这里显式构造内部构建器，避免自引用。
        services.Replace(ServiceDescriptor.Singleton<IPromptBuilder>(provider =>
        {
            var skillOptions = provider.GetRequiredService<IOptions<SkillOptions>>().Value;
            var inner = new ReActPromptBuilder(provider.GetRequiredService<IOptions<AgentOptions>>().Value.Mode);

            return skillOptions.Enabled
                ? new SkillAwarePromptBuilder(inner, provider.GetRequiredService<ISkillProvider>())
                : inner;
        }));

        return services;
    }
}
