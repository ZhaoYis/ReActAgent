using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools;

/// <summary>
/// 把多个工具注册表合并为一个。
/// </summary>
/// <remarks>
/// 合并后的查找按注册顺序进行：先命中者胜出。
/// 当多个来源注册了同名工具时，先注册的来源优先——
/// 这样本地内置工具可以覆盖远端 MCP 服务器的同名工具。
/// </remarks>
public sealed class CompositeToolRegistry : IToolRegistry
{
    private readonly IReadOnlyList<IToolRegistry> _registries;

    /// <summary>
    /// 使用给定的注册表集合初始化组合注册表。
    /// </summary>
    /// <param name="registries">子注册表集合，按优先级排列。</param>
    /// <exception cref="ArgumentNullException"><paramref name="registries"/> 为 <see langword="null"/> 时抛出。</exception>
    public CompositeToolRegistry(IEnumerable<IToolRegistry> registries)
    {
        ArgumentNullException.ThrowIfNull(registries);

        _registries = registries.ToList();
    }

    /// <summary>
    /// 获取合并后的全部工具定义。
    /// </summary>
    /// <remarks>
    /// 同名工具只保留优先级最高者的定义，与 <see cref="Resolve"/> 的查找行为保持一致。
    /// </remarks>
    /// <remarks>
    /// 本属性不缓存：子注册表各自独立可变（内置注册表可在运行期注册新工具，
    /// MCP 注册表会在连接建立后补齐工具），组合层无法知道它们何时变化，
    /// 缓存只会给出过期定义。各子注册表内部已自行缓存。
    /// </remarks>
    public IReadOnlyList<ToolDefinition> Definitions
    {
        get
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<ToolDefinition>();

            foreach (var registry in _registries)
            {
                foreach (var definition in registry.Definitions)
                {
                    if (seen.Add(definition.Function.Name))
                    {
                        result.Add(definition);
                    }
                }
            }

            return result;
        }
    }

    /// <summary>
    /// 判断指定名称的工具是否存在于任一子注册表中。
    /// </summary>
    /// <param name="name">待查找的工具名。</param>
    /// <returns>存在返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public bool Contains(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        return _registries.Any(registry => registry.Contains(name));
    }

    /// <summary>
    /// 按名称解析工具实例。
    /// </summary>
    /// <param name="name">待解析的工具名。</param>
    /// <returns>对应的工具实例。</returns>
    /// <exception cref="ToolNotFoundException">所有子注册表中都找不到该名称时抛出。</exception>
    public ITool Resolve(string name)
    {
        foreach (var registry in _registries)
        {
            if (registry.Contains(name))
            {
                return registry.Resolve(name);
            }
        }

        throw new ToolNotFoundException(name);
    }
}
