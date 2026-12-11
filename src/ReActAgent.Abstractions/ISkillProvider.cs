using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象技能来源，向 Agent 提供可用技能的清单与正文。
/// </summary>
public interface ISkillProvider
{
    /// <summary>
    /// 获取当前可用的全部技能。
    /// </summary>
    /// <returns>技能清单快照；顺序稳定，元素不可为 <see langword="null"/>。</returns>
    IReadOnlyList<AgentSkill> List();

    /// <summary>
    /// 按名称查找技能。
    /// </summary>
    /// <param name="name">技能名称；按大小写不敏感匹配。</param>
    /// <returns>找到的技能；未找到时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 未找到属于正常情况（模型可能凭记忆猜测技能名），因此不抛异常，
    /// 由调用方决定如何反馈给模型。
    /// </remarks>
    AgentSkill? Find(string name);
}
