using System.Collections.Concurrent;
using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把轨迹保存在内存中的实现。
/// </summary>
public sealed class MemoryTraceSink : ITraceSinkContributor
{
    private readonly ConcurrentQueue<AgentStep> _steps = new();
    private readonly ConcurrentQueue<TraceEvent> _events = new();
    private readonly StringBuilder _content = new();

    /// <summary>
    /// 获取已记录的轨迹步骤，按产生顺序排列。
    /// </summary>
    public IReadOnlyList<AgentStep> Steps => _steps.ToArray();

    /// <summary>
    /// 获取已记录的轨迹事件，按产生顺序排列。
    /// </summary>
    public IReadOnlyList<TraceEvent> Events => _events.ToArray();

    /// <summary>
    /// 获取已记录的全部内容增量拼接后的文本。
    /// </summary>
    public string Content => _content.ToString();

    /// <summary>
    /// 获取该来源当前是否启用。
    /// </summary>
    /// <remarks>
    /// 恒为 <see langword="true"/>：内存记录不依赖任何配置。
    /// </remarks>
    public bool IsEnabled => true;

    /// <summary>
    /// 记录一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    public void OnStep(AgentStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        _steps.Enqueue(step);
    }

    /// <summary>
    /// 记录一段内容增量。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    public void OnContentDelta(string delta)
    {
        if (!string.IsNullOrEmpty(delta))
        {
            _content.Append(delta);
        }
    }

    /// <summary>
    /// 记录一条轨迹事件。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    public void OnEvent(TraceEvent traceEvent)
    {
        ArgumentNullException.ThrowIfNull(traceEvent);
        _events.Enqueue(traceEvent);
    }

    /// <summary>
    /// 清空已记录的全部内容。
    /// </summary>
    public void Clear()
    {
        _steps.Clear();
        _events.Clear();
        _content.Clear();
    }
}
