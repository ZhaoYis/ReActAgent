using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象技能来源，向 Agent 提供可用技能的清单与正文。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现必须在整个生命周期内提供稳定的技能集合；
/// 名单一旦返回就不应再随调用变化，模型据此规划后续行动。</para>
/// <para><b>线程安全：</b>实现必须允许被并发调用；
/// 技能清单在启动时构建并缓存，运行期只读。</para>
/// <para><b>失败语义：</b>单个技能不可用（缺文件、格式非法等）不应导致整体失败，
/// 实现应跳过该技能并记录告警。</para>
/// </remarks>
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
