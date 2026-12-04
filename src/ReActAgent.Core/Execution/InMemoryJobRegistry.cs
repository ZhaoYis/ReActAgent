using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 进程内实现的时任务登记表。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只登记与查询任务，不执行任务。</para>
/// <para><b>存活期限：</b>登记项在 存活期限（默认 6 小时） 后过期，
/// 过期任务被清理——任务号不应永久占用内存。</para>
/// <para><b>线程安全：</b>本实现可被并发登记与查询。</para>
/// </remarks>
public sealed class InMemoryJobRegistry : IJobRegistry
{
    private readonly Dictionary<string, JobInfo> _jobs = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private readonly TimeSpan _timeToLive;
    private readonly Func<string> _idFactory;

    /// <summary>
    /// 使用默认参数初始化登记表。
    /// </summary>
    public InMemoryJobRegistry()
        : this(TimeSpan.FromHours(6))
    {
    }

    /// <summary>
    /// 使用给定的存活期限初始化登记表。
    /// </summary>
    /// <param name="timeToLive">登记项的存活期限；小于等于零表示永不过期。</param>
    public InMemoryJobRegistry(TimeSpan timeToLive)
        : this(timeToLive, () => $"job-{Guid.NewGuid():N}")
    {
    }

    /// <summary>
    /// 使用给定的存活期限与标识生成器初始化登记表。
    /// </summary>
    /// <param name="timeToLive">登记项的存活期限；小于等于零表示永不过期。</param>
    /// <param name="idFactory">任务标识生成器；测试用它产出可预测的标识。</param>
    /// <exception cref="ArgumentNullException"><paramref name="idFactory"/> 为 <see langword="null"/> 时抛出。</exception>
    public InMemoryJobRegistry(TimeSpan timeToLive, Func<string> idFactory)
    {
        ArgumentNullException.ThrowIfNull(idFactory);

        _timeToLive = timeToLive;
        _idFactory = idFactory;
    }

    /// <summary>
    /// 登记一个任务。
    /// </summary>
    /// <param name="job">任务信息；任务标识为空时由本实现生成。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>登记后的任务信息，含最终的任务标识。</returns>
    public Task<JobInfo> RegisterAsync(JobInfo job, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        var registered = string.IsNullOrWhiteSpace(job.Id)
            ? job with { Id = _idFactory(), StartedAt = job.StartedAt == default ? DateTimeOffset.UtcNow : job.StartedAt }
            : job;

        lock (_gate)
        {
            EvictExpired();
            _jobs[registered.Id] = registered;
        }

        return Task.FromResult(registered);
    }

    /// <summary>
    /// 更新任务状态与输出。
    /// </summary>
    /// <param name="jobId">任务标识。</param>
    /// <param name="status">新的状态；非运行中即视为已结束并记录完成时刻。</param>
    /// <param name="output">输出摘要。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>更新后的任务信息；任务不存在时返回 <see langword="null"/>。</returns>
    public Task<JobInfo?> UpdateAsync(
        string jobId,
        JobStatus status,
        string output = "",
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        lock (_gate)
        {
            if (!_jobs.TryGetValue(jobId, out var job))
            {
                return Task.FromResult<JobInfo?>(null);
            }

            var updated = job with
            {
                Status = status,
                Output = output,
                CompletedAt = status == JobStatus.Running ? null : DateTimeOffset.UtcNow,
            };

            _jobs[jobId] = updated;

            return Task.FromResult<JobInfo?>(updated);
        }
    }

    /// <summary>
    /// 查询任务。
    /// </summary>
    /// <param name="jobId">任务标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>任务信息；不存在或已过期时返回 <see langword="null"/>。</returns>
    public Task<JobInfo?> GetAsync(string jobId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        lock (_gate)
        {
            EvictExpired();

            return Task.FromResult(_jobs.TryGetValue(jobId, out var job) ? job : null);
        }
    }

    /// <summary>
    /// 清理过期登记项。
    /// </summary>
    /// <remarks>
    /// 调用方必须已持有锁。
    /// </remarks>
    private void EvictExpired()
    {
        if (_timeToLive <= TimeSpan.Zero)
        {
            return;
        }

        var deadline = DateTimeOffset.UtcNow - _timeToLive;

        foreach (var id in _jobs
            .Where(pair => pair.Value.StartedAt < deadline)
            .Select(pair => pair.Key)
            .ToArray())
        {
            _jobs.Remove(id);
        }
    }
}
