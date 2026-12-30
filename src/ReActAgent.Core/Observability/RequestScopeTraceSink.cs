using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把请求级轨迹出口与全局轨迹出口合并为一个输出目标。
/// </summary>
/// <remarks>
/// 全局 <see cref="ITraceSink"/> 跨请求共享，无法承载"只对本次请求有意义"的出口
/// （例如 HTTP SSE 推送）。本实现由请求作用域持有：先转发到全局出口，
/// 再转发到本次请求挂载的出口。挂载与摘除由调用方负责配对。
/// <para>
/// 本类型不实现 <see cref="ITraceSinkContributor"/>：全局出口由组合器汇聚，
/// 若本类型也参与组合会与自身依赖形成环。
/// </para>
/// </remarks>
public sealed class RequestScopeTraceSink : IRequestTraceSink
{
    private readonly ITraceSink _global;
    private readonly ILogger<RequestScopeTraceSink> _logger;
    private ITraceSink? _attached;

    /// <summary>
    /// 使用给定的全局出口初始化请求级出口。
    /// </summary>
    /// <param name="global">全局轨迹出口；为 <see langword="null"/> 时不向全局转发。</param>
    /// <param name="logger">可选的日志记录器，用于记录出口写入异常。</param>
    public RequestScopeTraceSink(ITraceSink? global = null, ILogger<RequestScopeTraceSink>? logger = null)
    {
        _global = global ?? NullTraceSink.Instance;
        _logger = logger ?? NullLogger<RequestScopeTraceSink>.Instance;
    }

    /// <summary>
    /// 挂载本次请求的出口；后挂载的目标替换先前挂载的目标。
    /// </summary>
    /// <param name="sink">请求级出口；为 <see langword="null"/> 时抛出。</param>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 挂载是转发而非替换：全局出口始终照常收到轨迹。
    /// </remarks>
    public void Attach(ITraceSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);

        // 并行工具调用可能同时推送增量，挂载槽的读写用原子交换保证一致。
        Interlocked.Exchange(ref _attached, sink);
    }

    /// <summary>
    /// 摘除当前挂载的出口；未挂载时不做任何事。
    /// </summary>
    public void Detach()
    {
        Interlocked.Exchange(ref _attached, null);
    }

    /// <summary>
    /// 把一个轨迹步骤转发给全局出口与当前挂载的出口。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    public void OnStep(AgentStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        Forward(sink => sink.OnStep(step), "步骤");
    }

    /// <summary>
    /// 把一段内容增量转发给全局出口与当前挂载的出口。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    public void OnContentDelta(string delta)
    {
        if (string.IsNullOrEmpty(delta))
        {
            return;
        }

        Forward(sink => sink.OnContentDelta(delta), "内容增量");
    }

    /// <summary>
    /// 把一条轨迹事件转发给全局出口与当前挂载的出口。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    public void OnEvent(TraceEvent traceEvent)
    {
        ArgumentNullException.ThrowIfNull(traceEvent);

        Forward(sink => sink.OnEvent(traceEvent), "事件");
    }

    private void Forward(Action<ITraceSink> write, string kind)
    {
        // 轨迹是旁路能力：单个出口失败不能拖垮主流程。
        try
        {
            write(_global);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "全局轨迹出口写入{Kind}时失败。", kind);
        }

        var attached = Volatile.Read(ref _attached);
        if (attached is null)
        {
            return;
        }

        try
        {
            write(attached);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "请求级轨迹出口写入{Kind}时失败。", kind);
        }
    }
}
