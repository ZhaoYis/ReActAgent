using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象 Agent 生命周期上的可拦截点。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>本接口只提供"观察"与"拒绝"两类能力：
/// 宿主可以感知 Agent 的关键节点，也可以拒绝某一次工具调用。
/// 它刻意不提供"改写消息"的能力——改写消息极易破坏工具调用与工具结果的配对关系，
/// 造成协议层面的非法序列。</para>
/// <para><b>契约：</b>实现不应阻塞过久；实现抛出的异常不会中断 Agent，
/// 由调用方捕获并降级为日志。</para>
/// <para><b>线程安全：</b>实现必须允许被并发调用。</para>
/// <para><b>生命周期：</b>实现通常是进程级单例。</para>
/// </remarks>
public interface IAgentHooks
{
    /// <summary>
    /// 在工具执行前被调用。
    /// </summary>
    /// <param name="call">即将执行的工具调用。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的判定。</param>
    /// <returns>返回 <see langword="false"/> 表示拒绝该次调用；其余情况一律放行。</returns>
    Task<bool> OnBeforeToolCallAsync(ToolCall call, CancellationToken ct = default);

    /// <summary>
    /// 在工具执行后被调用。
    /// </summary>
    /// <param name="call">已执行的工具调用。</param>
    /// <param name="result">工具执行结果（已按上限截断）。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    Task OnAfterToolCallAsync(ToolCall call, ToolResult result, CancellationToken ct = default);

    /// <summary>
    /// 在每轮推理完成后被调用。
    /// </summary>
    /// <param name="thought">本轮推理产出的思考文本；可能为空。</param>
    /// <param name="toolCalls">本轮请求的工具调用集合；产出最终答案时为空集合。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    Task OnReasoningCompletedAsync(
        string thought,
        IReadOnlyList<ToolCall> toolCalls,
        CancellationToken ct = default);

    /// <summary>
    /// 在任务终止前被调用。
    /// </summary>
    /// <param name="reason">终止原因标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    Task OnBeforeTerminationAsync(string reason, CancellationToken ct = default);

    /// <summary>
    /// 在给出最终答案后被调用。
    /// </summary>
    /// <param name="answer">最终答案文本。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步通知操作的任务。</returns>
    Task OnFinalAnswerAsync(string answer, CancellationToken ct = default);

    /// <summary>
    /// 在最终答案交付前被调用，允许宿主改写答案或拒绝交付。
    /// </summary>
    /// <param name="answer">模型给出的最终答案（已脱敏）。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>改写后的答案；返回 <see langword="null"/> 表示拒绝交付该答案。</returns>
    /// <remarks>
    /// <para><b>改写范围受限：</b>只允许改写最终答案这一条消息。
    /// 带工具调用的 assistant 消息与工具结果消息不在可改写范围内——
    /// 改写它们会破坏"每个工具调用都有对应结果"的配对关系，
    /// 造成协议层面的非法序列。</para>
    /// <para>拒绝交付时任务以护栏拒绝结束，不会把被拒绝的答案返回给调用方。</para>
    /// </remarks>
    Task<string?> OnRewriteFinalAnswerAsync(string answer, CancellationToken ct = default);
}
