using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示 ReAct 循环在达到迭代上限后仍未产出最终答案。
/// </summary>
public sealed class MaxIterationsExceededException : ReActException
{
    /// <summary>
    /// 使用给定的迭代上限与已产生的轨迹初始化异常。
    /// </summary>
    /// <param name="maxIterations">触发终止的迭代上限。</param>
    /// <param name="steps">达到上限前已产生的推理轨迹。</param>
    public MaxIterationsExceededException(int maxIterations, IReadOnlyList<AgentStep> steps)
        : base($"ReAct 循环达到迭代上限 {maxIterations} 仍未得到最终答案。已产生的轨迹共 {steps.Count} 步。")
    {
        MaxIterations = maxIterations;
        Steps = steps;
    }

    /// <summary>
    /// 获取触发终止的迭代上限。
    /// </summary>
    public int MaxIterations { get; }

    /// <summary>
    /// 获取达到上限前已产生的推理轨迹，可用于问题定位与轨迹回放。
    /// </summary>
    public IReadOnlyList<AgentStep> Steps { get; }
}
