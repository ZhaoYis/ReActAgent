namespace ReActAgent.Tools.Skills;

/// <summary>
/// 配置技能的来源与装载策略。
/// </summary>
/// <remarks>
/// 对应配置文件的 <c>Skills</c> 段。默认值取向是"默认关闭"：
/// 技能正文属于外部输入，未经审阅不应直接进入模型的上下文。
/// </remarks>
public sealed class SkillOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Skills";

    /// <summary>
    /// 获取或设置是否启用技能支持。
    /// </summary>
    /// <remarks>
    /// 默认关闭。关闭时不注册技能工具，系统提示词也不含技能清单，
    /// 行为与未引入技能支持时完全一致。
    /// </remarks>
    public bool Enabled { get; set; }

    /// <summary>
    /// 获取要扫描的技能目录列表。
    /// </summary>
    /// <remarks>
    /// <para>每个目录的直接子目录中若含 <c>SKILL.md</c>，即视为一个技能包。</para>
    /// <para>支持 <c>~</c> 表示用户主目录；目录不存在时只记录告警并跳过。</para>
    /// </remarks>
    public IList<string> Directories { get; } = [];

    /// <summary>
    /// 获取允许启用的技能名白名单。
    /// </summary>
    /// <remarks>
    /// 留空表示全部启用。用于只把少量可信技能暴露给模型。
    /// </remarks>
    public IList<string> AllowedSkills { get; } = [];

    /// <summary>
    /// 获取或设置最多启用的技能数量。
    /// </summary>
    /// <remarks>
    /// 超出时按扫描顺序截断并告警——技能清单会进入系统提示词，
    /// 数量过多既抬高成本，也会降低模型的选择精度。
    /// </remarks>
    public int MaxSkills { get; set; } = 50;

    /// <summary>
    /// 获取或设置单个技能正文的字符上限。
    /// </summary>
    /// <remarks>
    /// 超出部分会被截断并标注原始长度。
    /// </remarks>
    public int MaxBodyChars { get; set; } = 8000;

    /// <summary>
    /// 获取或设置是否开放技能附带资源的读取。
    /// </summary>
    /// <remarks>
    /// <para>默认关闭。开启后模型可以通过 <c>load_skill</c> 读取技能目录中的
    /// 附带文件（如参考资料、脚本）。</para>
    /// <para>即使开启，资源路径也必须是相对路径且位于技能目录内。</para>
    /// </remarks>
    public bool ExposeResources { get; set; }

    /// <summary>
    /// 获取或设置单个技能最多登记的资源文件数。
    /// </summary>
    /// <remarks>
    /// 只影响登记清单的大小，不影响资源内容的读取。
    /// </remarks>
    public int MaxResourcesPerSkill { get; set; } = 20;
}
