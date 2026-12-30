using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 查询任务状态的工具参数。
/// </summary>
public sealed record JobStatusParameters
{
    /// <summary>
    /// 获取任务标识。
    /// </summary>
    [Required]
    [Description("任务标识，由启动任务的工具返回")]
    public string JobId { get; init; } = string.Empty;
}

/// <summary>
/// 查询长时任务状态的工具。
/// </summary>
[Tool]
public sealed class GetJobStatusTool : ToolBase<JobStatusParameters>
{
    private readonly IJobRegistry? _jobs;

    /// <summary>
    /// 使用给定的任务登记表初始化工具。
    /// </summary>
    /// <param name="jobs">
    /// 任务登记表；为 <see langword="null"/> 时工具不可用：
    /// 没有登记表就没有可查询的任务。
    /// </param>
    public GetJobStatusTool(IJobRegistry? jobs = null)
    {
        _jobs = jobs;
    }

    /// <summary>
    /// 获取工具当前是否可用。
    /// </summary>
    /// <remarks>
    /// 依赖任务登记表：没有登记表的宿主不会看到该工具。
    /// </remarks>
    public override bool IsAvailable => _jobs is not null;

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "get_job_status";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "查询一个后台任务的状态与结果。任务号由启动任务的工具返回。";

    /// <summary>
    /// 查询任务状态。
    /// </summary>
    /// <param name="parameters">工具参数，包含任务标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>任务状态文本。</returns>
    /// <exception cref="ToolExecutionException">任务号为空或查不到任务时抛出。</exception>
    protected override async Task<string> ExecuteAsync(JobStatusParameters parameters, CancellationToken ct)
    {
        var jobId = parameters.JobId?.Trim();

        if (string.IsNullOrEmpty(jobId))
        {
            throw new ToolExecutionException("任务号不能为空。", null) { ToolName = Name };
        }

        if (_jobs is null)
        {
            throw new ToolExecutionException("当前进程没有任务登记表，无法查询后台任务。", null) { ToolName = Name };
        }

        var job = await _jobs.GetAsync(jobId, ct).ConfigureAwait(false);

        if (job is null)
        {
            throw new ToolExecutionException($"未找到任务 '{jobId}'。", null) { ToolName = Name };
        }

        var status = job.Status switch
        {
            JobStatus.Running => "运行中",
            JobStatus.Succeeded => "已完成",
            JobStatus.Failed => "失败",
            _ => job.Status.ToString()
        };

        var text = $"任务 {job.Id}：{status}（耗时 {job.Duration?.TotalSeconds.ToString("0.#") ?? "-"} 秒）";

        if (!string.IsNullOrWhiteSpace(job.Output))
        {
            text += Environment.NewLine + job.Output;
        }

        return text;
    }
}
