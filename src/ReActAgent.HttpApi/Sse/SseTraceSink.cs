using System.Threading.Channels;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.HttpApi.Sse;

/// <summary>
/// 把轨迹与内容增量写入 SSE 通道的输出目标。
/// </summary>
/// <remarks>
/// <para><b>为什么走通道：</b><see cref="ITraceSink"/> 的回调是同步的，
/// 而 HTTP 写出是异步的。直接把同步回调绑到异步写出上会阻塞 Agent 主循环，
/// 因此这里先入队、由后台任务统一写出。</para>
/// <para><b>失败语义：</b>通道已关闭时丢弃事件：客户端断开不应让 Agent 失败。</para>
/// <para><b>线程安全：</b>本实现可被并发调用。</para>
/// </remarks>
public sealed class SseTraceSink : ITraceSink
{
    private readonly Channel<string> _channel;

    /// <summary>
    /// 使用给定通道初始化输出目标。
    /// </summary>
    /// <param name="channel">承载 SSE 帧的通道。</param>
    /// <exception cref="ArgumentNullException"><paramref name="channel"/> 为 <see langword="null"/> 时抛出。</exception>
    public SseTraceSink(Channel<string> channel)
    {
        ArgumentNullException.ThrowIfNull(channel);

        _channel = channel;
    }

    /// <summary>
    /// 记录一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    /// <remarks>
    /// 步骤视图面向人读，事件通道已经覆盖同样的信息，这里不重复输出。
    /// </remarks>
    public void OnStep(AgentStep step)
    {
        // 步骤视图面向人读，事件通道已经覆盖同样的信息，这里不重复输出。
    }

    /// <summary>
    /// 把内容增量写成 SSE 帧。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    public void OnContentDelta(string delta)
    {
        if (string.IsNullOrEmpty(delta))
        {
            return;
        }

        var frame = SseEventFormatter.Format(
            SseEventFormatter.DeltaEvent,
            SseEventFormatter.Delta(delta).Data);

        TryWrite(frame);
    }

    /// <summary>
    /// 把轨迹事件写成 SSE 帧。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    public void OnEvent(TraceEvent traceEvent)
    {
        var frame = SseEventFormatter.Format(
            SseEventFormatter.EventEvent,
            SseEventFormatter.Event(traceEvent).Data);

        TryWrite(frame);
    }

    /// <summary>
    /// 写入一帧；通道已关闭时静默丢弃。
    /// </summary>
    /// <param name="frame">帧文本。</param>
    private void TryWrite(string frame) => _channel.Writer.TryWrite(frame);
}
