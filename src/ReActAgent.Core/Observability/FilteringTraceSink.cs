using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 按开关过滤轨迹通道的输出目标装饰器。
/// </summary>
/// <remarks>
/// <para><b>用途：</b>把同一个下游轨迹目标按通道裁剪后再交给某个执行体。
/// 典型场景是子代理：它的步骤与事件要进落盘与时间轴（排查成本与耗时要用），
/// 但内容增量不转发。</para>
/// <para><b>为什么不转发内容增量：</b>增量通道没有执行体标识
/// （见 <see cref="ITraceSink.OnContentDelta"/>），
/// 子代理的流式文本转发过去会与主代理的输出交错，
/// 并让主代理的"流式内容与最终答案去重"判定失真。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public sealed class FilteringTraceSink : ITraceSink
{
    private readonly ITraceSink _inner;
    private readonly bool _includeSteps;
    private readonly bool _includeEvents;
    private readonly bool _includeContentDeltas;

    /// <summary>
    /// 使用给定的下游与通道开关初始化装饰器。
    /// </summary>
    /// <param name="inner">下游轨迹输出目标。</param>
    /// <param name="includeSteps">是否转发步骤通道。</param>
    /// <param name="includeEvents">是否转发事件通道。</param>
    /// <param name="includeContentDeltas">是否转发内容增量通道。</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> 为 <see langword="null"/> 时抛出。</exception>
    public FilteringTraceSink(
        ITraceSink inner,
        bool includeSteps = true,
        bool includeEvents = true,
        bool includeContentDeltas = true)
    {
        ArgumentNullException.ThrowIfNull(inner);

        _inner = inner;
        _includeSteps = includeSteps;
        _includeEvents = includeEvents;
        _includeContentDeltas = includeContentDeltas;
    }

    /// <summary>
    /// 记录一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    public void OnStep(AgentStep step)
    {
        if (_includeSteps)
        {
            _inner.OnStep(step);
        }
    }

    /// <summary>
    /// 记录一段流式输出的内容增量。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    public void OnContentDelta(string delta)
    {
        if (_includeContentDeltas)
        {
            _inner.OnContentDelta(delta);
        }
    }

    /// <summary>
    /// 记录一条轨迹事件。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    public void OnEvent(TraceEvent traceEvent)
    {
        if (_includeEvents)
        {
            _inner.OnEvent(traceEvent);
        }
    }
}
