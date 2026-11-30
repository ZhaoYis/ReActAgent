namespace ReActAgent.Core.Resilience;

/// <summary>
/// 抽象失败重试策略。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现只在判定为"可重试"的异常上重试；
/// 协议错误、参数错误等确定性失败必须直接上抛。</para>
/// <para><b>线程安全：</b>实现应允许被并发调用。</para>
/// </remarks>
public interface IRetryPolicy
{
    /// <summary>
    /// 执行一个操作，失败时按策略重试。
    /// </summary>
    /// <typeparam name="T">操作的返回类型。</typeparam>
    /// <param name="operation">待执行的操作。</param>
    /// <param name="shouldRetry">可选的额外重试判定；返回 <see langword="false"/> 表示不再重试。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的重试等待。</param>
    /// <returns>操作成功后的返回值。</returns>
    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        Func<Exception, bool>? shouldRetry = null,
        CancellationToken ct = default);
}
