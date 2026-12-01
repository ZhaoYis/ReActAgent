using System.Reflection;
using ReActAgent.Abstractions;

namespace ReActAgent.Tools;

/// <summary>
/// 按程序集发现并注册工具。
/// </summary>
/// <remarks>
/// <para><b>能力边界：</b>本实现只做“标记式发现”——
/// 找到标了 <see cref="ToolAttribute"/> 的类型并实例化，
/// 工具的名称与说明一律取自 <see cref="ITool"/> 的实现，
/// 特性本身不携带任何额外信息。</para>
/// <para><b>发现条件：</b>被标注的类型必须实现 <see cref="ITool"/> 且提供公开的无参构造函数。
/// 需要配置才能工作的工具（例如需要沙箱根目录的文件工具）没有无参构造函数，
/// 因此不会被本实现发现，必须手工注册。</para>
/// </remarks>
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
