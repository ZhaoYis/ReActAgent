using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象多代理编排。
/// </summary>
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
