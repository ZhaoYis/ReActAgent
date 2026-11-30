using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象可对话的 Agent。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现负责"推理—行动—观测"循环，直到产出最终答案或触发终止条件。</para>
/// <para><b>幂等性：</b>不幂等——相同输入在模型与工具均为确定性时才会得到相同结果。</para>
/// <para><b>线程安全：</b>实现不得假设可被并发调用；会话记忆需由调用方通过不同的会话标识隔离。</para>
/// </remarks>
public interface IAgent
{
    /// <summary>
    /// 在全新会话中执行一次 ReAct 任务。
    /// </summary>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的推理与工具执行。</param>
    /// <returns>包含最终答案与完整轨迹的执行结果。</returns>
    /// <exception cref="Exceptions.MaxIterationsExceededException">达到迭代上限仍未产出最终答案时抛出。</exception>
    Task<AgentResult> RunAsync(string userInput, CancellationToken ct = default);

    /// <summary>
    /// 在既有会话中继续执行一次 ReAct 任务，模型可利用历史上下文。
    /// </summary>
    /// <param name="sessionId">会话标识；不存在时会自动创建。</param>
    /// <param name="userInput">用户的原始输入。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的推理与工具执行。</param>
    /// <returns>包含最终答案与完整轨迹的执行结果。</returns>
    /// <exception cref="Exceptions.MaxIterationsExceededException">达到迭代上限仍未产出最终答案时抛出。</exception>
    Task<AgentResult> ResumeAsync(string sessionId, string userInput, CancellationToken ct = default);
}
