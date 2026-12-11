using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象长时任务登记与查询能力。
/// </summary>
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
