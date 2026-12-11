using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象可被委派的子代理集合。
/// </summary>
public interface ISubAgentRegistry
{
    /// <summary>
    /// 获取可用子代理的名称与说明。
    /// </summary>
    IReadOnlyList<SubAgentInfo> Agents { get; }

    /// <summary>
    /// 按名字解析子代理。
    /// </summary>
    /// <param name="name">子代理名称。</param>
    /// <returns>对应的子代理。</returns>
    /// <exception cref="Exceptions.ToolNotFoundException">名字不存在时抛出。</exception>
    IAgent Resolve(string name);
}
