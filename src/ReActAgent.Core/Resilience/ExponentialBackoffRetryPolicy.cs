using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;

namespace ReActAgent.Core.Resilience;

/// <summary>
/// 指数退避重试策略。
/// </summary>
public sealed class ExponentialBackoffRetryPolicy : IRetryPolicy
{
    private readonly int _maxRetries;
    private readonly TimeSpan _baseDelay;
    private readonly TimeSpan _maxDelay;
    private readonly ILogger<ExponentialBackoffRetryPolicy> _logger;
    private readonly ITraceSink _trace;
    private readonly IRequestTraceSink? _requestTrace;

    /// <summary>
    /// 使用运行参数中的重试配置初始化策略。
    /// </summary>
    /// <param name="options">运行参数；提供最大重试次数与基准延迟。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <param name="trace">可选的轨迹输出目标；提供后重试事实会写入轨迹。</param>
    /// <param name="requestTrace">
    /// 可选的请求级轨迹出口；提供后重试事实写入该出口，该出口会转发到全局出口。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public ExponentialBackoffRetryPolicy(
        IOptions<AgentOptions> options,
        ILogger<ExponentialBackoffRetryPolicy>? logger = null,
        ITraceSink? trace = null,
        IRequestTraceSink? requestTrace = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        var value = options.Value;

        _maxRetries = Math.Max(0, value.MaxModelRetries);
        _baseDelay = value.RetryBaseDelay < TimeSpan.Zero ? TimeSpan.Zero : value.RetryBaseDelay;
        _maxDelay = _baseDelay * 32;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ExponentialBackoffRetryPolicy>
            .Instance;
        _trace = trace ?? NullTraceSink.Instance;
        _requestTrace = requestTrace;
    }

    /// <summary>
    /// 执行一个操作，失败时按策略重试。
    /// </summary>
    /// <typeparam name="T">操作的返回类型。</typeparam>
    /// <param name="operation">待执行的操作。</param>
    /// <param name="shouldRetry">可选的额外重试判定；返回 <see langword="false"/> 表示不再重试。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的重试等待。</param>
    /// <returns>操作成功后的返回值。</returns>
    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        Func<Exception, bool>? shouldRetry = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var predicate = shouldRetry ?? IsRetryable;

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await operation(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (attempt < _maxRetries && !ct.IsCancellationRequested && predicate(ex))
            {
                var delay = ComputeDelay(attempt);
                _logger.LogWarning(ex, "调用失败（第 {Attempt} 次尝试），将在 {Delay} 后重试。", attempt + 1, delay);
                RecordRetry(ex, attempt + 1, delay);
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 把一次重试写入轨迹。
    /// </summary>
    /// <remarks>
    /// 重试事实默认不可见：轨迹里只看到"一次很慢的调用"，
    /// 实际上可能重试了三次。写入后这类问题才能被区分出来。
    /// 优先写请求级出口：它会把事件转发到全局出口，两边都拿得到。
    /// </remarks>
    private void RecordRetry(Exception exception, int attempt, TimeSpan delay)
    {
        try
        {
            (_requestTrace ?? _trace).OnEvent(new TraceEvent
            {
                Type = TraceEventType.ModelRetry,
                Timestamp = DateTimeOffset.UtcNow,
                Name = ModelErrorNames.Classify(exception),
                ErrorName = ModelErrorNames.Classify(exception),
                ErrorReason = exception.Message,
                Attempt = attempt,
                DurationMs = delay.TotalMilliseconds
            });
        }
        catch (Exception ex)
        {
            // 轨迹是旁路能力：写入失败不能影响重试流程。
            _logger.LogWarning(ex, "写入重试轨迹失败。");
        }
    }

    /// <summary>
    /// 判断异常是否属于可重试的故障。
    /// </summary>
    /// <param name="exception">待判定的异常。</param>
    /// <returns>可重试返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 限流（429）与服务端错误（5xx）是瞬时故障，重试有意义；
    /// 鉴权失败（401/403）与地址错误（404）是配置问题，重试只会浪费时间。
    /// </remarks>
    private static bool IsRetryable(Exception exception)
    {
        return exception is ModelInvocationException { StatusCode: null or 429 } ||
               exception is ModelInvocationException { StatusCode: >= 500 };
    }

    private TimeSpan ComputeDelay(int attempt)
    {
        if (_baseDelay <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        var multiplier = 1 << Math.Min(attempt, 16);
        var delay = _baseDelay * multiplier;

        if (delay > _maxDelay)
        {
            delay = _maxDelay;
        }

        // 叠加 0~25% 抖动，打散并发重试的尖峰。
        var jitterFactor = 1.0 + Random.Shared.NextDouble() * 0.25;
        return TimeSpan.FromTicks((long)(delay.Ticks * jitterFactor));
    }
}
