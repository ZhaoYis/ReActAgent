using ReActAgent.Abstractions;
using ReActAgent.Tools;

namespace ReActAgent.Tests.Fakes;

/// <summary>
/// 构造测试用工具注册表的辅助方法。
/// </summary>
public static class ToolRegistryBuilder
{
    /// <summary>
    /// 创建一个包含指定工具的注册表。
    /// </summary>
    /// <param name="tools">待注册的工具。</param>
    /// <returns>注册表实例。</returns>
    public static IToolRegistry Build(params ITool[] tools)
    {
        var registry = new ToolRegistry();
        registry.RegisterRange(tools);
        return registry;
    }
}
