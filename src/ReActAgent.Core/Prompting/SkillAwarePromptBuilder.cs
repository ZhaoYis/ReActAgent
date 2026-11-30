using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Prompting;

/// <summary>
/// 在默认系统提示词之后追加技能清单的提示词构建器。
/// </summary>
/// <remarks>
/// <para><b>设计意图：</b>采用渐进式披露——提示词里只放技能的名称与用途说明，
/// 正文由模型通过 <c>load_skill</c> 工具按需加载。
/// 一次性注入全部技能正文会让每轮上下文随技能数线性膨胀。</para>
/// <para><b>契约：</b>没有可用技能时，返回值与内部构建器**完全一致**，
/// 保证未启用技能时行为与改造前相同。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发使用。</para>
/// </remarks>
public sealed class SkillAwarePromptBuilder : IPromptBuilder
{
    private readonly IPromptBuilder _inner;
    private readonly ISkillProvider _skills;

    /// <summary>
    /// 使用给定的内部构建器与技能来源初始化装饰器。
    /// </summary>
    /// <param name="inner">内部构建器，负责产出基础提示词。</param>
    /// <param name="skills">技能来源，提供可注入提示词的技能清单。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public SkillAwarePromptBuilder(IPromptBuilder inner, ISkillProvider skills)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(skills);

        _inner = inner;
        _skills = skills;
    }

    /// <summary>
    /// 构建系统提示词。
    /// </summary>
    /// <param name="tools">本次任务可用的工具定义集合。</param>
    /// <returns>系统提示词文本；没有可用技能时与内部构建器逐字节相同。</returns>
    public string BuildSystemPrompt(IReadOnlyList<ToolDefinition> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);

        var prompt = _inner.BuildSystemPrompt(tools);
        var skills = _skills.List();

        // 没有技能时原样返回：未启用技能的场景不应有任何行为差异。
        if (skills.Count == 0)
        {
            return prompt;
        }

        var builder = new StringBuilder(prompt);
        builder.AppendLine();
        builder.AppendLine();
        builder.AppendLine("可用技能：");

        var index = 0;

        foreach (var skill in skills)
        {
            // 没有用途说明的技能无法让模型判断何时使用，不进入清单。
            if (string.IsNullOrWhiteSpace(skill.Description))
            {
                continue;
            }

            index++;
            builder.AppendLine($"{index}. {skill.Name} —— {skill.Description}");
        }

        if (index == 0)
        {
            return prompt;
        }

        builder.AppendLine("（需要某个技能的详细步骤时，调用 load_skill 工具并传入技能名。若已加载过，请直接按说明执行，不要重复调用。）");

        return builder.ToString();
    }
}
