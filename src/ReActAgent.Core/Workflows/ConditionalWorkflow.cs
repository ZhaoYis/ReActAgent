using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Workflows;

/// <summary>
/// 条件编排：按顺序检查节点条件，执行第一个满足条件的节点。
/// </summary>
/// <remarks>
/// <para><b>适用场景：</b>分诊——先判断问题类型，再交给对应的处理路径。</para>
/// <para><b>失败语义：</b>没有任何节点满足条件时正常返回空输出，
/// 不视为错误：分诊结果就是"没有匹配项"。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发执行。</para>
/// </remarks>
public sealed class ConditionalWorkflow : IWorkflow
{
    /// <summary>
    /// 使用给定的节点初始化工作流。
    /// </summary>
    /// <param name="steps">节点集合，按检查顺序排列。</param>
    /// <param name="name">工作流名称。</param>
    /// <param name="fallback">
    /// 没有任何节点满足条件时使用的节点；为 <see langword="null"/> 时不执行任何节点。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="steps"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="ArgumentException">节点集合为空或存在空节点时抛出。</exception>
    public ConditionalWorkflow(
        IEnumerable<WorkflowStep> steps,
        string name = "conditional",
        WorkflowStep? fallback = null)
    {
        Steps = SequentialWorkflow.Validate(steps);

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Fallback = fallback;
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
    /// 节点按条件检查顺序排列；创建后不再变化。
    /// </remarks>
    public IReadOnlyList<WorkflowStep> Steps { get; }

    /// <summary>
    /// 获取兜底节点。
    /// </summary>
    public WorkflowStep? Fallback { get; }

    /// <summary>
    /// 执行第一个满足条件的节点。
    /// </summary>
    /// <param name="input">工作流的原始输入；节点条件按它判定。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>执行结果；没有任何节点命中且无兜底时返回空输出。</returns>
    /// <exception cref="Abstractions.Exceptions.MaxIterationsExceededException">
    /// 被选中的节点达到迭代上限仍未产出最终答案时抛出。
    /// </exception>
    public async Task<WorkflowResult> RunAsync(string input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var selected = Steps.FirstOrDefault(step => step.Condition is null || step.Condition(input))
            ?? Fallback;

        if (selected is null)
        {
            return new WorkflowResult { Output = string.Empty };
        }

        var stepInput = selected.InputMapper is null ? input : selected.InputMapper(input, null);
        var result = await selected.Agent.RunAsync(stepInput, ct).ConfigureAwait(false);

        return new WorkflowResult
        {
            Output = result.Content,
            StepOutputs = new Dictionary<string, string> { [selected.Name] = result.Content },
            ExecutedSteps = [selected.Name],
            Steps = result.Steps,
        };
    }
}
