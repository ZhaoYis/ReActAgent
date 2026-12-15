using ReActAgent.Abstractions;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 描述一个可被委派的子代理。
/// </summary>
/// <param name="Name">子代理名称，全局唯一。</param>
/// <param name="Description">子代理的职责说明；会拼进委派工具的描述，供模型选择。</param>
/// <param name="Factory">
/// 子代理实例的工厂。
/// 用工厂而不是现成实例，是为了让宿主在容器构建完成后再创建子代理
/// （子代理需要模型客户端等容器里的依赖）。
/// 依赖必须由组合根在创建注册项时绑定，注册表本身不持有服务提供者。
/// </param>
public sealed record SubAgentRegistration(string Name, string Description, Func<IAgent> Factory)
{
    /// <summary>
    /// 使用现成实例初始化注册项。
    /// </summary>
    /// <param name="name">子代理名称。</param>
    /// <param name="description">职责说明。</param>
    /// <param name="agent">子代理实例。</param>
    public SubAgentRegistration(string name, string description, IAgent agent)
        : this(name, description, () => agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
    }
}
