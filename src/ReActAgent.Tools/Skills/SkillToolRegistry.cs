using System.Text.Json;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools.Skills;

/// <summary>
/// 承载技能相关工具的注册表。
/// </summary>
public sealed class SkillToolRegistry : ISubToolRegistry
{
    private readonly IReadOnlyList<ITool> _tools;
    private readonly IReadOnlyList<ToolDefinition> _definitions;

    /// <summary>
    /// 使用技能加载工具与技能配置初始化注册表。
    /// </summary>
    /// <param name="skillTool">技能加载工具。</param>
    /// <param name="options">技能配置；未启用技能时注册表为空。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public SkillToolRegistry(LoadSkillTool skillTool, IOptions<SkillOptions> options)
        : this(ResolveTools(skillTool, options))
    {
    }

    /// <summary>
    /// 使用给定的工具集合初始化注册表。
    /// </summary>
    /// <param name="tools">工具集合；为空表示没有技能工具可用。</param>
    private SkillToolRegistry(IReadOnlyList<ITool> tools)
    {
        _tools = tools;
        _definitions = _tools
            .Select(tool => new ToolDefinition
            {
                Type = "function",
                Function = new ToolFunctionDefinition
                {
                    Name = tool.Name,
                    Description = tool.Description,
                    Parameters = tool.ParametersSchema.Clone()
                }
            })
            .ToArray();
    }

    /// <summary>
    /// 按技能配置决定注册表收录哪些工具。
    /// </summary>
    /// <param name="skillTool">技能加载工具。</param>
    /// <param name="options">技能配置。</param>
    /// <returns>启用技能时为技能加载工具，否则为空集合。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    private static IReadOnlyList<ITool> ResolveTools(LoadSkillTool skillTool, IOptions<SkillOptions> options)
    {
        ArgumentNullException.ThrowIfNull(skillTool);
        ArgumentNullException.ThrowIfNull(options);

        return options.Value.Enabled ? [skillTool] : [];
    }

    /// <summary>
    /// 创建一个空的技能工具注册表。
    /// </summary>
    /// <returns>空注册表。</returns>
    public static SkillToolRegistry Empty()
    {
        return new SkillToolRegistry([]);
    }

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
