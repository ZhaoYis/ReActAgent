using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 构造工具执行器，装配执行期需要的全部协作者。
/// </summary>
/// <remarks>
/// <para><b>为什么单独成类：</b>主代理与子代理都要拿到工具执行器。
/// 子代理若在宿主侧手工拼装，就会漏掉协作者——宿主钩子、审批策略与会话授权
/// 会对子代理静默失效，子代理因此成为绕过它们的后门。
/// 一条装配路径从根上消除了这种漂移。</para>
/// <para><b>边界：</b>本类只负责装配，不做业务判断；
/// 执行期参数（超时、并行、输出截断）由调用方给出，
/// 因为子代理的参数来自克隆出来的运行参数，与主代理的取值来源不同。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public static class ToolExecutorFactory
{
    /// <summary>
    /// 使用给定的注册表与执行参数构造工具执行器。
    /// </summary>
    /// <param name="provider">服务提供者，用于取钩子、确认器、授权记录与审批策略。</param>
    /// <param name="registry">工具注册表。</param>
    /// <param name="options">执行期参数（超时、并行、输出截断）。</param>
    /// <returns>装配好的工具执行器。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 钩子、确认器与授权记录取不到实现时按"未注册"处理：
    /// 它们的缺席只影响判定放行，不影响执行器可用。
    /// 审批策略与钩子选项则必须有值——审批策略缺失会让有副作用的工具
    /// 落到默认策略上，与主代理的策略不一致。
    /// </remarks>
    public static ToolExecutor Create(
        IServiceProvider provider,
        IToolRegistry registry,
        ToolExecutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(options);

        var logger = provider.GetService<ILogger<ToolExecutor>>();
        var collaborators = new ToolExecutionCollaborators(
            provider.GetService<IAgentHooks>(),
            provider.GetRequiredService<IOptions<AgentHooksOptions>>().Value,
            provider.GetService<IConfirmationProvider>(),
            provider.GetService<IToolGrantStore>());
        var approvalOptions = provider.GetRequiredService<IOptions<ToolApprovalOptions>>().Value;

        return new ToolExecutor(registry, options, logger, collaborators, approvalOptions);
    }
}
