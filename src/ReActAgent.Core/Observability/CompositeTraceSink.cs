using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把多个轨迹输出目标汇聚为一个。
/// </summary>
/// <remarks>
/// <para><b>用途：</b>让同一条轨迹同时流向多个去向（例如控制台与 JSONL 文件）。</para>
/// <para><b>线程安全：</b>本实现不加锁，各目标自行保证线程安全；
/// 广播是顺序执行的，因此目标的相对顺序与注册顺序一致。</para>
/// <para><b>失败语义：</b>单个目标抛出的异常会被捕获并记录，不会影响其它目标，
/// 也不会中断 Agent 主流程——轨迹输出属于旁路能力。</para>
/// </remarks>
public sealed class CompositeTraceSink : ITraceSink
{
    private readonly IReadOnlyList<ITraceSink> _sinks;
    private readonly ILogger _logger;

    /// <summary>
    /// 使用给定的轨迹输出目标列表初始化汇聚器。
    /// </summary>
    /// <param name="sinks">目标列表；为空时本实现不产生任何输出。</param>
    /// <param name="logger">可选的日志记录器，用于记录单个目标的输出异常。</param>
    /// <exception cref="ArgumentNullException"><paramref name="sinks"/> 为 <see langword="null"/> 时抛出。</exception>
    public CompositeTraceSink(IEnumerable<ITraceSink> sinks, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(sinks);

        _sinks = sinks.Where(sink => sink is not null).ToArray();
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    }

    /// <summary>
    /// 获取已汇聚的轨迹输出目标数量。
    /// </summary>
    public int Count => _sinks.Count;

    /// <summary>
    /// 把一个轨迹步骤广播给全部目标。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    public void OnStep(AgentStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        foreach (var sink in _sinks)
        {
            try
            {
                sink.OnStep(step);
            }
            catch (Exception ex)
            {
                // 轨迹是旁路能力：单个目标失败不能拖垮主流程。
                _logger.LogWarning(ex, "轨迹输出目标 {Sink} 写入步骤时失败。", sink.GetType().Name);
            }
        }
    }

    /// <summary>
    /// 把一段内容增量广播给全部目标。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    public void OnContentDelta(string delta)
    {
        if (string.IsNullOrEmpty(delta))
        {
            return;
        }

        foreach (var sink in _sinks)
        {
            try
            {
                sink.OnContentDelta(delta);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "轨迹输出目标 {Sink} 写入内容增量时失败。", sink.GetType().Name);
            }
        }
    }

    /// <summary>
    /// 把一条轨迹事件广播给全部目标。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    public void OnEvent(TraceEvent traceEvent)
    {
        ArgumentNullException.ThrowIfNull(traceEvent);

        foreach (var sink in _sinks)
        {
            try
            {
                sink.OnEvent(traceEvent);
            }
            catch (Exception ex)
            {
                // 轨迹是旁路能力：单个目标失败不能拖垮主流程。
                _logger.LogWarning(ex, "轨迹输出目标 {Sink} 写入事件时失败。", sink.GetType().Name);
            }
        }
    }
}
