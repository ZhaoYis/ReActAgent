namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Execution;
using ReActAgent.Tests.Fakes;
using ReActAgent.Tools.BuiltIn;

/// <summary>
/// 验证长时任务语义：登记、状态查询与后台执行。
/// </summary>
public sealed class LongRunningJobTests
{
    [Fact]
    public async Task 登记表_登记时未给任务号_自动生成()
    {
        var registry = new InMemoryJobRegistry();

        var job = await registry.RegisterAsync(new JobInfo { Description = "跑个任务" });

        job.Id.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task 登记表_更新状态_记录输出与完成时刻()
    {
        var registry = new InMemoryJobRegistry();

        var job = await registry.RegisterAsync(new JobInfo { Description = "跑个任务" });
        var updated = await registry.UpdateAsync(job.Id, JobStatus.Succeeded, "完成输出");

        updated.Should().NotBeNull();
        updated!.Status.Should().Be(JobStatus.Succeeded);
        updated.Output.Should().Be("完成输出");
        updated.CompletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task 登记表_查询不存在的任务_返回空()
    {
        var registry = new InMemoryJobRegistry();

        (await registry.GetAsync("missing")).Should().BeNull();
    }

    [Fact]
    public async Task 状态工具_任务完成_返回状态与输出()
    {
        var registry = new InMemoryJobRegistry();
        var job = await registry.RegisterAsync(new JobInfo { Description = "跑个任务" });
        await registry.UpdateAsync(job.Id, JobStatus.Succeeded, "全部完成");

        var tool = new GetJobStatusTool(registry);

        var result = await tool.ExecuteAsync(Call(job.Id));

        result.Content.Should().Contain("已完成");
        result.Content.Should().Contain("全部完成");
    }

    [Fact]
    public async Task 状态工具_任务不存在_抛出工具执行异常()
    {
        var tool = new GetJobStatusTool(new InMemoryJobRegistry());

        var act = async () => await tool.ExecuteAsync(Call("missing"));

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task Shell后台执行_返回任务号_任务稍后变为已完成()
    {
        var registry = new InMemoryJobRegistry();

        var options = new ReActAgent.Tools.Options.ToolOptions { EnableShellTool = true };
        options.ShellAllowedCommands.Add("echo");

        var tool = new ShellTool(Options.Create(options), registry);

        var result = await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"echo hello","background":true}""",
        });

        result.Content.Should().Contain("任务号");

        var jobId = ExtractJobId(result.Content);
        var job = await WaitForCompletionAsync(registry, jobId);

        job.Should().NotBeNull();
        job!.Status.Should().Be(JobStatus.Succeeded);
        job.Output.Should().Contain("hello");
    }

    [Fact]
    public async Task Shell后台执行_输出量超过管道缓冲区_任务仍能完成()
    {
        // 管道缓冲区有限（通常 64KB）：若先等进程退出再读输出，
        // 子进程写满管道后会阻塞在写上而永远不退出，任务永远停在运行中。
        var registry = new InMemoryJobRegistry();

        var options = new ReActAgent.Tools.Options.ToolOptions { EnableShellTool = true };
        options.ShellAllowedCommands.Add("sh");

        var tool = new ShellTool(Options.Create(options), registry);

        var result = await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson =
                """{"command":"sh -c \"i=0; while [ $i -lt 8000 ]; do echo 0123456789012345678901234567890123456789; i=$((i+1)); done\"","background":true}""",
        });

        result.Content.Should().Contain("任务号");

        var jobId = ExtractJobId(result.Content);
        var job = await WaitForCompletionAsync(registry, jobId);

        job.Should().NotBeNull();
        job!.Status.Should().Be(JobStatus.Succeeded);
        job.Output.Should().Contain("退出码：0");
    }

    [Fact]
    public async Task Shell后台执行_没有任务登记表_拒绝执行()
    {
        var options = new ReActAgent.Tools.Options.ToolOptions { EnableShellTool = true };
        options.ShellAllowedCommands.Add("echo");

        var tool = new ShellTool(Options.Create(options));

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"echo hello","background":true}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>().WithMessage("*任务登记表*");
    }

    [Fact]
    public async Task Shell后台执行_任务登记失败_抛出工具执行异常()
    {
        // 进程已经跑起来了：登记失败时必须回收，否则留下孤儿进程。
        var registry = new FailingJobRegistry();

        var options = new ReActAgent.Tools.Options.ToolOptions { EnableShellTool = true };
        options.ShellAllowedCommands.Add("echo");

        var tool = new ShellTool(Options.Create(options), registry);

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"echo hello","background":true}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>()
            .WithMessage("*登记失败*");
    }

    [Fact]
    public async Task Shell后台执行_任务登记失败_已启动的进程被回收()
    {
        // 登记失败时必须杀掉已启动的进程，否则留下无人观察的孤儿进程。
        // 用"先等一会儿再落地标记"的命令验证：进程被杀掉，标记就不会出现。
        var marker = Path.Combine(Path.GetTempPath(), $"reactagent-orphan-{Guid.NewGuid():N}.marker");
        var registry = new FailingJobRegistry();

        var options = new ReActAgent.Tools.Options.ToolOptions { EnableShellTool = true };
        options.ShellAllowedCommands.Add("sh");

        var tool = new ShellTool(Options.Create(options), registry);

        try
        {
            var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
            {
                Id = "c1",
                FunctionName = "run_shell",
                ArgumentsJson = $$"""{"command":"sh -c \"sleep 1; touch {{marker}}\"","background":true}""",
            });

            await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>()
                .WithMessage("*登记失败*");

            // 等过标记本该落地的时间：进程若没被杀掉，标记就会出现。
            await Task.Delay(TimeSpan.FromSeconds(2));

            File.Exists(marker).Should().BeFalse();
        }
        finally
        {
            if (File.Exists(marker))
            {
                File.Delete(marker);
            }
        }
    }

    /// <summary>
    /// 构造一次任务查询调用。
    /// </summary>
    /// <param name="jobId">任务标识。</param>
    /// <returns>工具调用。</returns>
    private static Abstractions.Models.ToolCall Call(string jobId) => new()
    {
        Id = "c1",
        FunctionName = "get_job_status",
        ArgumentsJson = $"{{\"jobId\":\"{jobId}\"}}",
    };

    /// <summary>
    /// 从提示文本中取出任务号。
    /// </summary>
    /// <param name="text">提示文本。</param>
    /// <returns>任务号。</returns>
    private static string ExtractJobId(string text)
    {
        var marker = "任务号 ";
        var start = text.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = text.IndexOf('。', start);

        return text[start..end].Trim();
    }

    /// <summary>
    /// 等待任务结束。
    /// </summary>
    /// <param name="registry">任务登记表。</param>
    /// <param name="jobId">任务标识。</param>
    /// <returns>结束时的任务信息；超时返回 <see langword="null"/>。</returns>
    private static async Task<JobInfo?> WaitForCompletionAsync(IJobRegistry registry, string jobId)
    {
        for (var i = 0; i < 100; i++)
        {
            var job = await registry.GetAsync(jobId);

            if (job is { Status: not JobStatus.Running })
            {
                return job;
            }

            await Task.Delay(50);
        }

        return null;
    }

    /// <summary>
    /// 登记必定失败的测试替身。
    /// </summary>
    private sealed class FailingJobRegistry : IJobRegistry
    {
        public Task<JobInfo> RegisterAsync(JobInfo job, CancellationToken ct = default) =>
            throw new InvalidOperationException("登记表不可用");

        public Task<JobInfo?> UpdateAsync(
            string jobId,
            JobStatus status,
            string output = "",
            CancellationToken ct = default) =>
            Task.FromResult<JobInfo?>(null);

        public Task<JobInfo?> GetAsync(string jobId, CancellationToken ct = default) =>
            Task.FromResult<JobInfo?>(null);
    }
}
