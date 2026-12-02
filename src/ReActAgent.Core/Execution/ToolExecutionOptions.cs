namespace ReActAgent.Core.Execution;

/// <summary>
/// 配置工具执行的行为。
/// </summary>
public sealed class ToolExecutionOptions
{
    /// <summary>
    /// 获取或设置单次工具调用的超时时间。
    /// </summary>
    /// <remarks>
    /// 超时会被转换为失败观测回喂模型，而不是让整个流程中断。
    /// </remarks>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 获取或设置是否并行执行同一轮中的多个工具调用。
    /// </summary>
    public bool AllowParallel { get; set; } = true;

    /// <summary>
    /// 获取或设置单次工具输出回喂给模型的最大字符数，超出部分会被截断。
    /// </summary>
    /// <remarks>
    /// 截断后的内容既是回喂模型的观测，也是写入轨迹的记录。
    /// </remarks>
    public int MaxOutputChars { get; set; } = 4000;
}
