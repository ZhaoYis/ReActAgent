namespace ReActAgent.Core.Workflows;

/// <summary>
/// 抽象多代理编排。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只负责"按某种模式编排若干节点"，
/// 不负责节点内部的推理——每个节点就是一个 <see cref="Abstractions.IAgent"/>，
/// 工作流对它的内部一无所知。</para>
/// <para><b>契约：</b>节点失败时按实现约定处理（顺序工作流直接抛出，
/// 并行工作流等待其余节点结束后抛出首个异常）。</para>
/// <para><b>线程安全：</b>实现必须允许多次并发执行；
/// 单次执行内部的状态由实现自己保证。</para>
/// </remarks>
public interface IWorkflow
{
    /// <summary>
    /// 获取工作流名称，用于日志与结果标识。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 获取工作流的节点。
    /// </summary>
    IReadOnlyList<WorkflowStep> Steps { get; }

    /// <summary>
    /// 执行一次工作流。
    /// </summary>
    /// <param name="input">工作流的原始输入。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>执行结果。</returns>
    Task<WorkflowResult> RunAsync(string input, CancellationToken ct = default);
}
