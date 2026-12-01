using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Termination;

/// <summary>
/// 描述一次终止判定所处的上下文。
/// </summary>
public sealed record TerminationContext
{
    /// <summary>
    /// 获取当前迭代序号。
    /// </summary>
    /// <remarks>
    /// 该值是**已完成的迭代轮数**，从 1 开始：第一轮结束时为 1。
    /// 与 <c>AgentStep.Iteration</c>（从 0 开始的步骤下标）不是同一个口径。
    /// </remarks>
    public required int Iteration { get; init; }

    /// <summary>
    /// 获取当前的消息历史。
    /// </summary>
    public IReadOnlyList<ChatMessage> Messages { get; init; } = [];

    /// <summary>
    /// 获取最近一次推理是否给出了最终答案。
    /// </summary>
    public bool HasFinalAnswer { get; init; }

    /// <summary>
    /// 获取最近一次推理是否请求了工具调用。
    /// </summary>
    public bool HasToolCalls { get; init; }

    /// <summary>
    /// 获取当前连续发生错误的工具调用次数。
    /// </summary>
    /// <remarks>
    /// 一次成功的工具调用会把该计数清零，因此它反映的是"连续失败"而非"累计失败"。
    /// </remarks>
    public int ConsecutiveErrors { get; init; }
}
