namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述一个可被 Agent 装载的技能。
/// </summary>
public sealed record AgentSkill
{
    /// <summary>
    /// 获取技能标识，全局唯一，建议使用 <c>snake_case</c>。
    /// </summary>
    /// <remarks>
    /// 模型通过该名称请求加载技能正文，因此必须能稳定定位到同一份技能。
    /// </remarks>
    public required string Name { get; init; }

    /// <summary>
    /// 获取技能用途说明，回答"什么情况下该用它"。
    /// </summary>
    /// <remarks>
    /// 该说明会进入系统提示词的技能清单，是模型选择技能的唯一依据，
    /// 因此应写得具体且可判断。
    /// </remarks>
    public required string Description { get; init; }

    /// <summary>
    /// 获取技能正文，即 frontmatter 之后的 Markdown 说明。
    /// </summary>
    /// <remarks>
    /// 正文可能很长，宿主应按长度上限截断后再交付给模型。
    /// </remarks>
    public required string Body { get; init; }

    /// <summary>
    /// 获取技能的来源文件路径，仅用于诊断与日志。
    /// </summary>
    /// <remarks>
    /// 该值不得进入提示词：暴露绝对路径会把本机目录结构泄露给模型。
    /// </remarks>
    public string? SourcePath { get; init; }

    /// <summary>
    /// 获取技能附带资源的相对路径清单。
    /// </summary>
    /// <remarks>
    /// <para>相对路径均相对于技能目录，不含任何绝对路径成分。</para>
    /// <para>该清单只做登记，不代表资源可被读取：
    /// 是否开放读取由宿主的开关决定。</para>
    /// </remarks>
    public IReadOnlyList<string> Resources { get; init; } = [];
}
