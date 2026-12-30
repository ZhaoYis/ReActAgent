using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tests.Fakes;

/// <summary>
/// 永不返回的模型客户端：用于验证取消与超时路径。
/// </summary>
/// <remarks>
/// 调用会一直阻塞到取消令牌被触发，随后抛出 <see cref="OperationCanceledException"/>。
/// </remarks>
public sealed class BlockingChatModel : IChatModel
{
    /// <summary>
    /// 获取已收到的请求次数。
    /// </summary>
    public int CallCount { get; private set; }

    /// <summary>
    /// 阻塞直到取消令牌被触发。
    /// </summary>
    /// <param name="request">补全请求。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>不会正常完成的任务。</returns>
    public async Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default)
    {
        CallCount++;
        await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
        throw new InvalidOperationException("不可达：取消后不会走到这里。");
    }

    /// <summary>
    /// 阻塞直到取消令牌被触发。
    /// </summary>
    /// <param name="request">补全请求。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>不会正常完成的增量序列。</returns>
    public async IAsyncEnumerable<ChatResponseChunk> StreamAsync(
        ChatRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation]
        CancellationToken ct = default)
    {
        CallCount++;
        await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
        yield break;
    }
}
