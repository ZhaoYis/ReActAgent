using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象智能体灵魂的来源。
/// </summary>
public interface ISoulProvider
{
    /// <summary>
    /// 获取当前生效的灵魂。
    /// </summary>
    /// <returns>
    /// 当前灵魂；未启用或装载失败时返回 <see langword="null"/>。
    /// </returns>
    AgentSoul? Current();
}
