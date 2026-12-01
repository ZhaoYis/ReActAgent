using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 抽象 ReAct 轨迹的输出目标。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现必须是非阻塞的：轨迹输出不应显著拖慢 Agent 主循环。</para>
/// <para><b>线程安全：</b>实现必须允许被并发调用。</para>
/// <para><b>失败语义：</b>轨迹输出失败不得影响 Agent 主流程，
/// 实现应自行吞掉输出异常（或由 Agent 侧兜底捕获）。</para>
/// </remarks>
public interface ITraceSink
{
    /// <summary>
    /// 记录一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    void OnStep(AgentStep step);

    /// <summary>
    /// 记录一段流式输出的内容增量。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    /// <remarks>
    /// 该回调用于把模型的思考过程实时透出，实现方通常直接写出而不换行。
    /// </remarks>
    void OnContentDelta(string delta);

    /// <summary>
    /// 记录一条轨迹事件。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    /// <remarks>
    /// <para>本方法是默认实现：不实现它的事件输出目标仍可编译并正常工作，
    /// 只是收不到事件通道的数据。</para>
    /// <para>事件通道与 <see cref="OnStep"/> 并行存在：
    /// 前者面向机器可读的链路视图，后者面向人读的阶段视图。</para>
    /// </remarks>
    void OnEvent(TraceEvent traceEvent)
    {
        // 默认空实现：未启用事件通道的输出目标不受影响。
    }
}
