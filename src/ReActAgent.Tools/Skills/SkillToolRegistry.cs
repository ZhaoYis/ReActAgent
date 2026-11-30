using System.Text.Json;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools.Skills;

/// <summary>
/// 承载技能相关工具的注册表。
/// </summary>
/// <remarks>
/// <para><b>存在理由：</b>技能工具与内置工具分属不同的来源，
/// 但模型看到的是扁平的工具命名空间，因此需要一个可与内置注册表并列组合的注册表。</para>
/// <para><b>降级：</b>技能未启用时注册表为空，组合后不会给模型带来任何额外工具。</para>
/// <para><b>线程安全：</b>注册表在构造后不再变化，可并发读取。</para>
/// </remarks>
public sealed class SkillToolRegistry : IToolRegistry
{
    private readonly IReadOnlyList<ITool> _tools;
    private readonly IReadOnlyList<ToolDefinition> _definitions;

    /// <summary>
    /// 使用给定的工具集合初始化注册表。
    /// </summary>
    /// <param name="tools">工具集合；为空表示没有技能工具可用。</param>
    /// <exception cref="ArgumentNullException"><paramref name="tools"/> 为 <see langword="null"/> 时抛出。</exception>
    public SkillToolRegistry(IEnumerable<ITool> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);

        _tools = tools.Where(tool => tool is not null).ToArray();
        _definitions = _tools
            .Select(tool => new ToolDefinition
            {
                Type = "function",
                Function = new ToolFunctionDefinition
                {
                    Name = tool.Name,
                    Description = tool.Description,
                    Parameters = tool.ParametersSchema.Clone(),
                },
            })
            .ToArray();
    }

    /// <summary>
    /// 创建一个空的技能工具注册表。
    /// </summary>
    /// <returns>空注册表。</returns>
    public static SkillToolRegistry Empty() => new([]);

    /// <summary>
    /// 获取已注册的工具数量。
    /// </summary>
    public int Count => _tools.Count;

    /// <summary>
    /// 获取全部工具定义。
    /// </summary>
    public IReadOnlyList<ToolDefinition> Definitions => _definitions;

    /// <summary>
    /// 判断指定名称的工具是否已注册。
    /// </summary>
    /// <param name="name">待查找的工具名。</param>
    /// <returns>已注册返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public bool Contains(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        return _tools.Any(tool => string.Equals(tool.Name, name, StringComparison.Ordinal));
    }

    /// <summary>
    /// 按名称解析工具实例。
    /// </summary>
    /// <param name="name">待解析的工具名。</param>
    /// <returns>对应的工具实例。</returns>
    /// <exception cref="ToolNotFoundException">名称未注册时抛出。</exception>
    public ITool Resolve(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            throw new ToolNotFoundException(name ?? string.Empty);
        }

        foreach (var tool in _tools)
        {
            if (string.Equals(tool.Name, name, StringComparison.Ordinal))
            {
                return tool;
            }
        }

        throw new ToolNotFoundException(name);
    }
}
