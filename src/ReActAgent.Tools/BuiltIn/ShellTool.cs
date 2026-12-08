using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.Options;
namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// Shell 命令工具的参数。
/// </summary>
public sealed record ShellCommandParameters
{
    /// <summary>
    /// 获取要执行的命令。
    /// </summary>
    [Required]
    [Description("要执行的命令及其参数，例如 ls -la；不支持管道与重定向")]
    public string Command { get; init; } = string.Empty;

    /// <summary>
    /// 获取是否在后台执行。
    /// </summary>
    [Description("是否在后台执行：true 表示立即返回任务号，稍后用 get_job_status 查询结果")]
    public bool Background { get; init; }
}

/// <summary>
/// 执行本机命令的工具。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>有。会启动子进程执行命令，可能修改系统状态。
/// 该工具默认关闭，必须通过 <see cref="ToolOptions.EnableShellTool"/> 显式开启。</para>
/// <para><b>权限与路径约束：</b>命令名必须通过允许列表或黑名单校验——
/// 允许列表非空时只允许名单内的命令，否则命令名不得命中黑名单；
/// 命令被拆分后直接执行，不经过 shell，因此不支持管道、重定向与通配符展开。</para>
/// <para><b>失败条件：</b>工具未启用、命令命中黑名单、命令不存在或执行超时时抛出
/// <see cref="ToolExecutionException"/>。</para>
/// </remarks>
[Tool]
public sealed class ShellTool : ToolBase<ShellCommandParameters>, IToolRiskMetadata
{
    private readonly ToolOptions _options;
    private readonly IJobRegistry? _jobs;

    /// <summary>
    /// 使用给定的工具配置初始化工具。
    /// </summary>
    /// <param name="options">工具配置，提供开关、黑名单与超时设置。</param>
    /// <param name="jobs">
    /// 任务登记表；为 <see langword="null"/> 时不支持后台执行。
    /// </param>
    public ShellTool(ToolOptions options, IJobRegistry? jobs = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
        _jobs = jobs;
    }

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "run_shell";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "执行一条本机命令并返回其标准输出与错误输出。该工具默认关闭，且不支持管道与重定向。";

    /// <summary>
    /// 执行命令。
    /// </summary>
    /// <param name="parameters">工具参数，包含命令文本。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>命令输出文本。</returns>
    /// <exception cref="ToolExecutionException">工具未启用、命令被拒绝、超时或执行失败时抛出。</exception>
    protected override async Task<string> ExecuteAsync(ShellCommandParameters parameters, CancellationToken ct)
    {
        if (!_options.EnableShellTool)
        {
            throw new ToolExecutionException("Shell 工具当前处于关闭状态，无法执行命令。");
        }

        var arguments = Tokenize(parameters.Command);
        if (arguments.Count == 0)
        {
            throw new ToolExecutionException("命令为空。");
        }

        var executable = Path.GetFileName(arguments[0]);

        EnsureAllowed(executable);

        var startInfo = new ProcessStartInfo
        {
            FileName = arguments[0],
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var argument in arguments.Skip(1))
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (parameters.Background)
        {
            return await StartBackgroundAsync(startInfo, parameters.Command).ConfigureAwait(false);
        }

        using var process = new Process { StartInfo = startInfo };

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new ToolExecutionException($"无法启动命令 '{arguments[0]}'：{ex.Message}", ex) { ToolName = Name };
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.ShellTimeoutSeconds)));

        // 读取任务必须挂在超时令牌上：否则超时杀进程后，
        // 读取任务会一直挂着直到管道关闭，留下无人观察的任务。
        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutSource.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutSource.Token);

        try
        {
            await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryKill(process);
            throw;
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw new ToolExecutionException(
                $"命令执行超时（{_options.ShellTimeoutSeconds} 秒）：{parameters.Command}", null)
            { ToolName = Name };
        }

        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);

        var output = new StringBuilder();
        output.Append($"退出码：{process.ExitCode}").Append(Environment.NewLine);

        if (!string.IsNullOrWhiteSpace(stdout))
        {
            output.Append("标准输出：").Append(Environment.NewLine).Append(stdout).Append(Environment.NewLine);
        }

        if (!string.IsNullOrWhiteSpace(stderr))
        {
            output.Append("错误输出：").Append(Environment.NewLine).Append(stderr);
        }

        return output.ToString();
    }

    /// <summary>
    /// 在后台启动命令并登记任务。
    /// </summary>
    /// <param name="startInfo">进程启动参数。</param>
    /// <param name="command">命令文本，用于任务描述。</param>
    /// <returns>带任务号的提示文本。</returns>
    /// <exception cref="ToolExecutionException">未配置任务登记表或进程启动失败时抛出。</exception>
    private async Task<string> StartBackgroundAsync(ProcessStartInfo startInfo, string command)
    {
        if (_jobs is null)
        {
            throw new ToolExecutionException("后台执行需要任务登记表：宿主未注册 IJobRegistry。", null)
            {
                ToolName = Name,
            };
        }

        var process = new Process { StartInfo = startInfo };

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            process.Dispose();
            throw new ToolExecutionException($"无法启动命令 '{startInfo.FileName}'：{ex.Message}", ex) { ToolName = Name };
        }

        var job = await RegisterBackgroundJobAsync(process, command).ConfigureAwait(false);

        // 进程与登记表都是进程级资源：后台任务负责收尾并更新状态。
        _ = Task.Run(() => CompleteBackgroundJobAsync(process, job.Id));

        return $"任务已启动，任务号 {job.Id}。用 get_job_status 查询进度与结果。";
    }

    /// <summary>
    /// 登记后台任务；登记失败时回收已启动的进程。
    /// </summary>
    /// <param name="process">已启动的进程。</param>
    /// <param name="command">命令文本，用于任务描述。</param>
    /// <returns>登记后的任务信息。</returns>
    /// <exception cref="ToolExecutionException">登记失败时抛出，进程已被回收。</exception>
    private async Task<JobInfo> RegisterBackgroundJobAsync(Process process, string command)
    {
        try
        {
            return await _jobs!.RegisterAsync(new JobInfo
            {
                ToolName = Name,
                Description = command,
                Status = JobStatus.Running,
                StartedAt = DateTimeOffset.UtcNow,
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 进程已经跑起来了：登记失败时必须回收，
            // 否则留下一个无人观察的孤儿进程。
            TryKill(process);
            process.Dispose();

            throw new ToolExecutionException($"后台任务登记失败：{ex.Message}", ex) { ToolName = Name };
        }
    }

    /// <summary>
    /// 等待后台命令结束并更新任务状态。
    /// </summary>
    /// <param name="process">目标进程。</param>
    /// <param name="jobId">任务标识。</param>
    /// <returns>表示异步操作的任务。</returns>
    private async Task CompleteBackgroundJobAsync(Process process, string jobId)
    {
        try
        {
            // 读取任务必须先于等待退出启动：
            // 管道缓冲区是有限的（通常 64KB），子进程写满后会阻塞在写上，
            // 永远等不到退出——先等退出再读会形成死锁。
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            await process.WaitForExitAsync().ConfigureAwait(false);

            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);

            var output = new StringBuilder();
            output.Append("退出码：").Append(process.ExitCode).Append(Environment.NewLine);

            if (!string.IsNullOrWhiteSpace(stdout))
            {
                output.Append("标准输出：").Append(Environment.NewLine).Append(stdout).Append(Environment.NewLine);
            }

            if (!string.IsNullOrWhiteSpace(stderr))
            {
                output.Append("错误输出：").Append(Environment.NewLine).Append(stderr);
            }

            if (_jobs is not null)
            {
                await _jobs.UpdateAsync(
                    jobId,
                    process.ExitCode == 0 ? JobStatus.Succeeded : JobStatus.Failed,
                    output.ToString()).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            if (_jobs is not null)
            {
                await _jobs.UpdateAsync(jobId, JobStatus.Failed, ex.Message).ConfigureAwait(false);
            }
        }
        finally
        {
            process.Dispose();
        }
    }

    /// <summary>
    /// 判定命令是否允许执行。
    /// </summary>
    /// <param name="executable">命令名（不含目录）。</param>
    /// <exception cref="ToolExecutionException">命令不在允许列表内或命中黑名单时抛出。</exception>
    /// <remarks>
    /// 允许列表非空时启用允许列表模式：只有名单内的命令可以执行，
    /// 黑名单让位于这份显式授权——名单本身就是使用者写下的授权范围。
    /// 允许列表为空时沿用黑名单语义。
    /// </remarks>
    private void EnsureAllowed(string executable)
    {
        if (_options.ShellAllowedCommands.Count > 0)
        {
            if (!_options.ShellAllowedCommands.Contains(executable, StringComparer.OrdinalIgnoreCase))
            {
                throw new ToolExecutionException($"命令 '{executable}' 不在允许列表内，已被拒绝执行。");
            }

            return;
        }

        if (_options.ShellCommandBlacklist.Contains(executable, StringComparer.OrdinalIgnoreCase))
        {
            throw new ToolExecutionException($"命令 '{executable}' 命中黑名单，已被拒绝执行。");
        }
    }

    /// <summary>
    /// 尝试终止仍在运行的进程。
    /// </summary>
    /// <param name="process">目标进程。</param>
    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // 进程已退出，无需处理。
        }
        catch (NotSupportedException)
        {
            // 平台不支持终止进程树，忽略即可。
        }
    }

    /// <summary>
    /// 把命令行文本拆分为可执行文件与参数。
    /// </summary>
    /// <param name="command">命令行文本。</param>
    /// <returns>拆分后的参数序列。</returns>
    /// <remarks>
    /// 拆分后直接以参数数组启动进程，不经过 shell 解析，
    /// 因此管道、重定向与命令连接都无法生效——这是刻意的安全限制。
    /// 双引号内的内容会被视为单个参数。
    /// </remarks>
    private static IReadOnlyList<string> Tokenize(string command)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        foreach (var character in command)
        {
            if (character == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (char.IsWhiteSpace(character) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }

                continue;
            }

            current.Append(character);
        }

        if (current.Length > 0)
        {
            result.Add(current.ToString());
        }

        return result;
    }
    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>执行进程恒为 <see cref="ToolRisk.Dangerous"/>。</returns>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.Dangerous;

}
