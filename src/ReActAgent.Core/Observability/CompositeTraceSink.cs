using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把多个轨迹输出目标汇聚为一个。
/// </summary>
public sealed class CompositeTraceSink : ITraceSink
{
    private readonly IReadOnlyList<ITraceSinkContributor> _sinks;
    private readonly ILogger<CompositeTraceSink> _logger;

    /// <summary>
    /// 使用给定的轨迹输出目标列表初始化汇聚器。
    /// </summary>
    /// <param name="sinks">
    /// 目标列表；为空时本实现不产生任何输出。
    /// 取贡献者而非 <see cref="ITraceSink"/>：汇聚结果本身也是输出目标，
    /// 同类型注入会形成循环依赖。
    /// </param>
    /// <param name="logger">可选的日志记录器，用于记录单个目标的输出异常。</param>
    /// <exception cref="ArgumentNullException"><paramref name="sinks"/> 为 <see langword="null"/> 时抛出。</exception>
    public CompositeTraceSink(IEnumerable<ITraceSinkContributor> sinks, ILogger<CompositeTraceSink>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(sinks);

        // 未启用的来源不汇入：是否输出是来源自己的配置，组合层只负责取舍。
        _sinks = sinks.Where(sink => sink.IsEnabled).ToArray();
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<CompositeTraceSink>.Instance;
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
