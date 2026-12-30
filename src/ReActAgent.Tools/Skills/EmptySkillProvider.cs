using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools.Skills;

/// <summary>
/// 不提供任何技能的来源。
/// </summary>
public sealed class EmptySkillProvider : ISkillProvider
{
    /// <summary>
    /// 获取共享的空技能来源实例。
    /// </summary>
    public static EmptySkillProvider Instance { get; } = new();

    /// <summary>
    /// 获取空的技能清单。
    /// </summary>
    public IReadOnlyList<AgentSkill> List()
    {
        return [];
    }

    /// <summary>
    /// 查找技能；本实现永远找不到。
    /// </summary>
    /// <param name="name">技能名称。</param>
    /// <returns>恒为 <see langword="null"/>。</returns>
    public AgentSkill? Find(string name)
    {
        return null;
    }
}
