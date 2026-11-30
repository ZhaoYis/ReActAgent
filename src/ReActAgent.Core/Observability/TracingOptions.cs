namespace ReActAgent.Core.Observability;

/// <summary>
/// 配置轨迹的输出目标。
/// </summary>
/// <remarks>
/// 对应配置文件的 <c>Tracing</c> 段。控制台输出属于宿主职责，
/// 因此控制台开关的具体实现在 Cli 项目中完成；本段只声明"要输出到哪"，
/// 不关心具体渲染方式。
/// </remarks>
public sealed class TracingOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Tracing";

    /// <summary>
    /// 获取或设置是否把轨迹输出到控制台。
    /// </summary>
    /// <remarks>
    /// 默认开启。关闭后仍可单独开启 JSONL 文件输出。
    /// </remarks>
    public bool Console { get; set; } = true;

    /// <summary>
    /// 获取或设置 JSONL 轨迹文件路径。
    /// </summary>
    /// <remarks>
    /// 留空表示不写文件。父目录不存在时会自动创建；
    /// 文件以追加方式写入，每行一个 JSON 对象，便于用 <c>jq</c> 离线分析。
    /// </remarks>
    public string? JsonlPath { get; set; }
}
