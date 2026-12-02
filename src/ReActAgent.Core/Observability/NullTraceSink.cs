using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 不输出任何轨迹的空实现。
/// </summary>
/// <remarks>
/// 用于不需要可观测性的场景，避免调用方到处判空。
/// </remarks>
public sealed class NullTraceSink : ITraceSink
{
    /// <summary>
    /// 获取共享的空轨迹输出实例。
    /// </summary>
    public static NullTraceSink Instance { get; } = new();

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
