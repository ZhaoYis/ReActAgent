using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 不输出任何轨迹的空实现。
/// </summary>
public sealed class NullTraceSink : ITraceSinkContributor
{
    /// <summary>
    /// 获取共享的空轨迹输出实例。
    /// </summary>
    public static NullTraceSink Instance { get; } = new();

    /// <summary>
    /// 获取该来源当前是否启用。
    /// </summary>
    /// <remarks>
    /// 恒为 <see langword="false"/>：空实现只是占位，不产出任何输出。
    /// </remarks>
    public bool IsEnabled => false;

    /// <summary>
    /// 记录一个轨迹步骤；本实现不产生任何输出。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    public void OnStep(AgentStep step)
    {
        // 空实现：有意不输出任何内容。
    }

    /// <summary>
    /// 记录一段内容增量；本实现不产生任何输出。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    public void OnContentDelta(string delta)
    {
        // 空实现：有意不输出任何内容。
    }

    /// <summary>
    /// 记录一条轨迹事件；本实现不产生任何输出。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    public void OnEvent(TraceEvent traceEvent)
    {
        // 空实现：有意不输出任何内容。
    }
}
