using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Workflows;

/// <summary>
/// 顺序编排：节点按声明顺序依次执行，每个节点接收上一个节点的输出。
/// </summary>
/// <remarks>
/// <para><b>适用场景：</b>流水线式的处理——先检索、再分析、最后成文。</para>
/// <para><b>失败语义：</b>任一节点失败立即抛出，后续节点不再执行。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发执行。</para>
/// </remarks>
public sealed class SequentialWorkflow : IWorkflow
{
    /// <summary>
    /// 使用给定的节点初始化工作流。
    /// </summary>
    /// <param name="steps">节点集合，按执行顺序排列。</param>
    /// <param name="name">工作流名称。</param>
    /// <exception cref="ArgumentNullException"><paramref name="steps"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="ArgumentException">节点集合为空或存在空节点时抛出。</exception>
    public SequentialWorkflow(IEnumerable<WorkflowStep> steps, string name = "sequential")
    {
        Steps = Validate(steps);

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <summary>
    /// 获取工作流名称。
    /// </summary>
    /// <remarks>
    /// 名称用于日志与结果标识，创建后不再变化。
    /// </remarks>
    public string Name { get; }

    /// <summary>
    /// 获取工作流的节点。
    /// </summary>
    /// <remarks>
    /// 节点按声明顺序排列，也就是执行顺序；创建后不再变化。
    /// </remarks>
    public IReadOnlyList<WorkflowStep> Steps { get; }

    /// <summary>
    /// 按声明顺序依次执行节点。
    /// </summary>
    /// <param name="input">工作流的原始输入。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>执行结果；最终输出取自最后一个节点。</returns>
    /// <exception cref="Abstractions.Exceptions.MaxIterationsExceededException">
    /// 某个节点达到迭代上限仍未产出最终答案时抛出。
    /// </exception>
    public async Task<WorkflowResult> RunAsync(string input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var outputs = new Dictionary<string, string>();
        var executed = new List<string>();
        var steps = new List<AgentStep>();

        string? upstream = null;

        foreach (var step in Steps)
        {
            ct.ThrowIfCancellationRequested();

            var stepInput = step.InputMapper is null
                ? upstream ?? input
                : step.InputMapper(input, upstream);

            var result = await step.Agent.RunAsync(stepInput, ct).ConfigureAwait(false);

            outputs[step.Name] = result.Content;
            executed.Add(step.Name);
            steps.AddRange(result.Steps);
            upstream = result.Content;
        }

        return new WorkflowResult
        {
            Output = upstream ?? string.Empty,
            StepOutputs = outputs,
            ExecutedSteps = executed,
            Steps = steps,
        };
    }

    /// <summary>
    /// 校验节点集合。
    /// </summary>
    /// <param name="steps">待校验的节点集合。</param>
    /// <returns>校验通过的节点集合。</returns>
    /// <exception cref="ArgumentException">集合为空或存在空节点时抛出。</exception>
    internal static IReadOnlyList<WorkflowStep> Validate(IEnumerable<WorkflowStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var list = steps.ToArray();

        if (list.Length == 0)
        {
            throw new ArgumentException("工作流至少需要一个节点。", nameof(steps));
        }

        if (list.Any(s => s is null))
        {
            throw new ArgumentException("工作流节点不允许为空。", nameof(steps));
        }

        return list;
    }
}
