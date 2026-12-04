using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Workflows;

/// <summary>
/// 并行编排：所有节点同时执行，接收同一份输入。
/// </summary>
/// <remarks>
/// <para><b>适用场景：</b>对同一问题的多种视角——分别做评审、查资料、算数据，
/// 汇总后综合。</para>
/// <para><b>失败语义：</b>等待全部节点结束后抛出首个异常；
/// 已完成节点的结果不会返回给调用方。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发执行。</para>
/// </remarks>
public sealed class ConcurrentWorkflow : IWorkflow
{
    /// <summary>
    /// 使用给定的节点初始化工作流。
    /// </summary>
    /// <param name="steps">节点集合，将同时执行。</param>
    /// <param name="name">工作流名称。</param>
    /// <exception cref="ArgumentNullException"><paramref name="steps"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="ArgumentException">节点集合为空或存在空节点时抛出。</exception>
    public ConcurrentWorkflow(IEnumerable<WorkflowStep> steps, string name = "concurrent")
    {
        Steps = SequentialWorkflow.Validate(steps);

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public IReadOnlyList<WorkflowStep> Steps { get; }

    /// <inheritdoc />
    public async Task<WorkflowResult> RunAsync(string input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var tasks = Steps.Select(step => RunStepAsync(step, input, ct)).ToArray();

        // 并行执行：单个节点失败不影响其余节点；异常在全部结束后统一抛出。
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var outputs = new Dictionary<string, string>();
        var executed = new List<string>();
        var steps = new List<AgentStep>();

        foreach (var (step, result) in Steps.Zip(results, (step, result) => (step, result)))
        {
            outputs[step.Name] = result.Content;
            executed.Add(step.Name);
            steps.AddRange(result.Steps);
        }

        return new WorkflowResult
        {
            Output = string.Join(Environment.NewLine, results.Select(r => r.Content)),
            StepOutputs = outputs,
            ExecutedSteps = executed,
            Steps = steps,
        };
    }

    /// <summary>
    /// 执行单个节点。
    /// </summary>
    /// <param name="step">节点。</param>
    /// <param name="input">工作流输入。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>节点执行结果。</returns>
    private static async Task<AgentResult> RunStepAsync(WorkflowStep step, string input, CancellationToken ct)
    {
        var stepInput = step.InputMapper is null ? input : step.InputMapper(input, null);

        return await step.Agent.RunAsync(stepInput, ct).ConfigureAwait(false);
    }
}
