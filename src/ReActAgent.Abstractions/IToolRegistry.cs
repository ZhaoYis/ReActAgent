using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象工具注册表，向模型提供可用工具的集合。
/// </summary>
public interface IToolRegistry
{
    /// <summary>
    /// 获取当前注册的全部工具定义。
    /// </summary>
    IReadOnlyList<ToolDefinition> Definitions { get; }

    /// <summary>
    /// 判断指定名称的工具是否已注册。
    /// </summary>
    /// <param name="name">待查找的工具名。</param>
    /// <returns>已注册返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    bool Contains(string name);

    /// <summary>
    /// 按名称解析工具实例。
    /// </summary>
    /// <param name="name">待解析的工具名。</param>
    /// <returns>对应的工具实例。</returns>
    /// <exception cref="Exceptions.ToolNotFoundException">名称未注册时抛出。</exception>
    ITool Resolve(string name);
}
