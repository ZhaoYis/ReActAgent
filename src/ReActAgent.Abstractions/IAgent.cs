using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象可对话的 Agent。
/// </summary>
public interface IAgent
{
    /// <summary>
    /// 在全新会话中执行一次任务。
    /// </summary>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的推理与工具执行。</param>
    /// <returns>包含最终答案与完整轨迹的执行结果。</returns>
    /// <exception cref="Exceptions.MaxIterationsExceededException">达到迭代上限仍未产出最终答案时抛出。</exception>
    Task<AgentResult> RunAsync(string userInput, CancellationToken ct = default);

    /// <summary>
    /// 在既有会话中继续执行一次任务，模型可利用历史上下文。
    /// </summary>
    /// <param name="sessionId">会话标识；不存在时会自动创建。</param>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的推理与工具执行。</param>
    /// <returns>包含最终答案与完整轨迹的执行结果。</returns>
    /// <exception cref="Exceptions.MaxIterationsExceededException">达到迭代上限仍未产出最终答案时抛出。</exception>
    Task<AgentResult> ResumeAsync(string sessionId, string userInput, CancellationToken ct = default);

    /// <summary>
    /// 使用结构化决策恢复一个挂起会话。
    /// </summary>
    /// <param name="sessionId">挂起会话的标识。</param>
    /// <param name="decision">用户对待处理交互提交的决策。</param>
    /// <param name="ct">用于中止恢复任务的取消令牌。</param>
    /// <returns>恢复后的执行结果。</returns>
    /// <exception cref="NotSupportedException">当前 Agent 不支持结构化交互恢复时抛出。</exception>
    Task<AgentResult> ResumeWithDecisionAsync(
        string sessionId,
        PendingInteractionDecision decision,
        CancellationToken ct = default)
    {
        return Task.FromException<AgentResult>(new NotSupportedException("当前 Agent 不支持结构化交互恢复。"));
    }
}
