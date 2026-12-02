using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Soul;

/// <summary>
/// 配置智能体人设（灵魂）的来源与内容。
/// </summary>
/// <remarks>
/// <para>对应配置文件的 <c>Soul</c> 段。人设是<b>系统级</b>配置：
/// 同一套配置下的所有会话共享同一份人设，不随会话变化。</para>
/// <para>取值优先级：<c>Path</c> 指向的文件 &gt; <see cref="Description"/> &gt; 内置人设。</para>
/// </remarks>
public sealed class SoulOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Soul";

    /// <summary>
    /// 获取或设置是否启用人设。
    /// </summary>
    /// <remarks>
    /// 默认启用。关闭后系统提示词不含任何身份信息，
    /// 与引入人设之前完全一致。
    /// </remarks>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 获取或设置智能体名字。
    /// </summary>
    /// <remarks>
    /// 默认取 <see cref="AgentSoul.DefaultName"/>。
    /// 名字与人设正文相互独立：换名字不必重写人设。
    /// </remarks>
    public string Name { get; set; } = AgentSoul.DefaultName;

    /// <summary>
    /// 获取或设置人设文件路径。
    /// </summary>
    /// <remarks>
    /// <para>文件内容<b>整体</b>作为人设正文使用，不做任何解析。</para>
    /// <para>指向具体文件时按该文件读取；指向目录时读取目录下的 <c>SOUL.md</c>。
    /// 支持 <c>~</c> 表示用户主目录，相对路径按当前工作目录解析。</para>
    /// <para>留空表示不使用文件。文件缺失或超限时记录告警并回落到内联描述或内置人设。</para>
    /// </remarks>
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置内联人设正文。
    /// </summary>
    /// <remarks>
    /// 留空表示使用内置人设。仅在未配置文件时生效。
    /// </remarks>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置人设文件的大小上限（字节）。
    /// </summary>
    /// <remarks>
    /// 超出上限的文件被拒绝装载，避免异常大的文件占满上下文。
    /// </remarks>
    public int MaxFileBytes { get; set; } = 64 * 1024;
}
