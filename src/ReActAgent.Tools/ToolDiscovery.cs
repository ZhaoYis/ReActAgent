using System.Reflection;
using ReActAgent.Abstractions;

namespace ReActAgent.Tools;

/// <summary>
/// 按程序集发现并注册工具。
/// </summary>
public static class ToolDiscovery
{
    /// <summary>
    /// 扫描程序集并注册其中所有标注了 <see cref="ToolAttribute"/> 的工具。
    /// </summary>
    /// <param name="registry">目标注册表。</param>
    /// <param name="assembly">待扫描的程序集。</param>
    /// <returns>成功注册的工具数量。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 被标注的类型必须实现 <see cref="ITool"/> 且提供公开的无参构造函数；
    /// 不满足条件的类型会被跳过，而不是让整个发现流程失败。
    /// </remarks>
    public static int RegisterFromAssembly(ToolRegistry registry, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(assembly);

        var count = 0;

        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface || type.IsGenericTypeDefinition)
            {
                continue;
            }

            if (type.GetCustomAttribute<ToolAttribute>() is null)
            {
                continue;
            }

            if (!typeof(ITool).IsAssignableFrom(type))
            {
                continue;
            }

            var constructor = type.GetConstructor(Type.EmptyTypes);
            if (constructor is null)
            {
                continue;
            }

            registry.Register((ITool)constructor.Invoke(null));
            count++;
        }

        return count;
    }
}
