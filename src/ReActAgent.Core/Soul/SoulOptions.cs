namespace ReActAgent.Core.Soul;

/// <summary>
/// 配置智能体人设的来源与内容。
/// </summary>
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
    /// 获取或设置人设文件的大小上限（字节）。
    /// </summary>
    /// <remarks>
    /// 超出上限的文件被拒绝装载，避免异常大的文件占满上下文。
    /// </remarks>
    public int MaxFileBytes { get; set; } = 64 * 1024;
}
