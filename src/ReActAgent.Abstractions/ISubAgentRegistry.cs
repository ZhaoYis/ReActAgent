using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象可被委派的子代理集合。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只负责"按名字找到子代理"与"列出可用子代理"，
/// 不负责编排，也不负责决定何时委派——那是调用方与模型的事。</para>
/// <para><b>契约：</b>解析不存在的名字时抛出
/// <see cref="Exceptions.ToolNotFoundException"/>。</para>
/// <para><b>线程安全：</b>实现必须允许并发调用。</para>
/// </remarks>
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
