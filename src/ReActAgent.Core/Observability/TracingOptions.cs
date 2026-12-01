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

    /// <summary>
    /// 获取或设置是否在控制台输出轨迹时间轴。
    /// </summary>
    /// <remarks>
    /// 默认开启。时间轴把模型调用、工具执行与重试按真实时间排布，
    /// 用于回答"时间花到哪儿去了"。
    /// </remarks>
    public bool ShowTimeline { get; set; } = true;

    /// <summary>
    /// 获取或设置是否把流式内容增量写入轨迹文件。
    /// </summary>
    /// <remarks>
    /// <para>默认关闭：内容增量按分片到达，一个长回复可能产生上千行，
    /// 会显著放大文件体积与写系统调用次数。</para>
    /// <para>需要逐字回放时才开启。</para>
    /// </remarks>
    public bool IncludeContentDeltas { get; set; }

    /// <summary>
    /// 获取或设置单条轨迹记录中文本字段的最大字符数。
    /// </summary>
    /// <remarks>
    /// 超长内容会被截断并标注原始长度；截断是必要的，
    /// 否则超长工具输出会把轨迹文件撑爆。
    /// </remarks>
    public int MaxEventChars { get; set; } = 4000;

    /// <summary>
    /// 获取或设置是否在写入前脱敏疑似密钥的内容。
    /// </summary>
    /// <remarks>
    /// 默认开启。工具输出与模型回复可能包含凭据，
    /// 写进轨迹文件等同于泄漏到磁盘上的明文日志。
    /// </remarks>
    public bool RedactSecrets { get; set; } = true;
}
