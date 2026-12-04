using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象长时任务登记与查询能力。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只负责登记任务与查询状态；
/// 任务本身怎么执行由工具负责。</para>
/// <para><b>生命周期：</b>登记项通常有存活期限，
/// 过期后由实现清理——任务号不应永久占用内存。</para>
/// <para><b>线程安全：</b>实现必须允许并发登记与查询。</para>
/// </remarks>
public interface IJobRegistry
{
    /// <summary>
    /// 登记一个任务。
    /// </summary>
    /// <param name="job">任务信息；其中的 <see cref="JobInfo.Id"/> 可以为空，由实现生成。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>登记后的任务信息，含最终的任务标识。</returns>
    Task<JobInfo> RegisterAsync(JobInfo job, CancellationToken ct = default);

    /// <summary>
    /// 更新任务状态。
    /// </summary>
    /// <param name="jobId">任务标识。</param>
    /// <param name="status">新的状态。</param>
    /// <param name="output">输出摘要。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>更新后的任务信息；任务不存在时返回 <see langword="null"/>。</returns>
    Task<JobInfo?> UpdateAsync(
        string jobId,
        JobStatus status,
        string output = "",
        CancellationToken ct = default);

    /// <summary>
    /// 查询任务。
    /// </summary>
    /// <param name="jobId">任务标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>任务信息；不存在时返回 <see langword="null"/>。</returns>
    Task<JobInfo?> GetAsync(string jobId, CancellationToken ct = default);
}
