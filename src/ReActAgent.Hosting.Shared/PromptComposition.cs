namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Prompting;
using ReActAgent.Tools.Skills;

/// <summary>
/// 装配提示词构建器。
/// </summary>
/// <remarks>
/// <para><b>为什么用装饰器：</b>启用技能时在默认系统提示词之后追加技能清单，
/// 未启用时保持默认构建器——两条路径共用同一个入口，
/// 不会出现"某个宿主忘了加装饰器"的情况。</para>
/// <para><b>顺序约定：</b>用 <c>Replace</c> 覆盖默认实现，
/// 保证容器里只留一个提示词构建器。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
internal static class PromptComposition
{
    /// <summary>
    /// 注册带技能清单的提示词构建器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 <see langword="null"/> 时抛出。</exception>
    public static void Add(IServiceCollection services)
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
    }
}
