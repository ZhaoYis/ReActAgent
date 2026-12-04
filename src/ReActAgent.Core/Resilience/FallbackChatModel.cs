using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Resilience;

/// <summary>
/// 按顺序在多个模型客户端之间做故障转移的装饰器。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只负责"主模型不可用时换下一个"，
/// 不改变请求内容，也不改变重试策略——同一模型上的重试仍由
/// <see cref="IRetryPolicy"/> 负责。</para>
/// <para><b>切换条件：</b>只对可重试故障切换（限流 429、服务端错误 5xx、
/// 网络异常）。鉴权失败、参数错误等 4xx 不切换：
/// 换一台机器大概率得到同样的错误，只会掩盖真实原因。</para>
/// <para><b>流式约束：</b>流式调用只有在**尚未产出任何分片**时才能切换；
/// 已经吐出内容后再换模型会把两段回答拼在一起，比失败更糟。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public sealed class FallbackChatModel : IChatModel
{
    private readonly IReadOnlyList<IChatModel> _models;
    private readonly ILogger _logger;

    /// <summary>
    /// 使用给定的模型序列初始化故障转移模型。
    /// </summary>
    /// <param name="models">按优先级排列的模型客户端；第一个是主模型。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentException">模型序列为空时抛出。</exception>
    /// <exception cref="ArgumentNullException"><paramref name="models"/> 为 <see langword="null"/> 或序列中含空元素时抛出。</exception>
    public FallbackChatModel(IEnumerable<IChatModel> models, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(models);

        _models = models.ToArray();

        if (_models.Count == 0)
        {
            throw new ArgumentException("故障转移至少需要一个模型客户端。", nameof(models));
        }

        if (_models.Any(m => m is null))
        {
            throw new ArgumentNullException(nameof(models), "模型序列中不允许出现空元素。");
        }

        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// 获取当前生效的模型数量。
    /// </summary>
    public int ModelCount => _models.Count;

    /// <summary>
    /// 依次尝试各模型，直到有一个成功返回。
    /// </summary>
    /// <param name="request">补全请求；各模型收到的是同一份请求。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>第一个成功模型的响应。</returns>
    /// <exception cref="Abstractions.Exceptions.ModelInvocationException">
    /// 全部模型都失败时抛出，内层异常为最后一次失败。
    /// </exception>
    public async Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        Exception? lastError = null;

        for (var i = 0; i < _models.Count; i++)
        {
            try
            {
                return await _models[i].CompleteAsync(request, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (IsSwitchable(ex))
            {
                // 只有可重试故障才切换：鉴权与参数错误换服务商也只会得到同样的错误。
                lastError = ex;
                _logger.LogWarning(ex, "模型调用失败，切换到下一个模型（序号 {Index}）。", i + 2);
            }
        }

        throw new ModelInvocationException(
            $"全部 {_models.Count} 个模型均调用失败。",
            lastError);
    }

    /// <summary>
    /// 依次尝试各模型，直到有一个成功产出分片。
    /// </summary>
    /// <param name="request">补全请求；各模型收到的是同一份请求。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>增量片段的异步序列。</returns>
    /// <exception cref="Abstractions.Exceptions.ModelInvocationException">
    /// 全部模型都失败时抛出。
    /// </exception>
    /// <remarks>
    /// 只有在尚未产出任何分片时才会切换模型：
    /// 已经吐给调用方的内容无法撤回，换模型会把两段回答拼在一起。
    /// </remarks>
    public async IAsyncEnumerable<ChatResponseChunk> StreamAsync(
        ChatRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        for (var i = 0; i < _models.Count; i++)
        {
            var enumerator = _models[i].StreamAsync(request, ct).GetAsyncEnumerator(ct);
            var emitted = false;
            Exception? failure = null;

            // 手动推进枚举器：迭代器方法里不能在带 catch 的 try 块中 yield，
            // 因此异常捕获与产出必须分开。
            while (true)
            {
                bool hasNext;

                try
                {
                    hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    await enumerator.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
                catch (Exception ex)
                {
                    failure = ex;
                    break;
                }

                if (!hasNext)
                {
                    break;
                }

                emitted = true;
                yield return enumerator.Current;
            }

            await enumerator.DisposeAsync().ConfigureAwait(false);

            if (failure is null)
            {
                yield break;
            }

            if (emitted || i >= _models.Count - 1 || !IsSwitchable(failure))
            {
                throw failure;
            }

            // 只有还没吐出任何分片时才允许换模型：已经输出的内容无法撤回。
            _logger.LogWarning(failure, "主模型流式调用失败，切换到下一个模型（序号 {Index}）。", i + 2);
        }

        throw new ModelInvocationException($"全部 {_models.Count} 个模型均调用失败。");
    }

    /// <summary>
    /// 判断故障是否值得切换模型。
    /// </summary>
    /// <param name="exception">捕获到的异常。</param>
    /// <returns>可切换返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 只认限流与服务端错误：这两类故障换一个服务商通常能绕开。
    /// 鉴权、参数与协议错误属于配置或实现问题，切换只会掩盖根因。
    /// </remarks>
    private static bool IsSwitchable(Exception exception) =>
        exception is ModelInvocationException { StatusCode: null or 429 or >= 500 };
}
