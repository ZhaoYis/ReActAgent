namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象"观测只在本次任务内有效"的可选接口。
/// </summary>
/// <remarks>
/// <para><b>为什么需要：</b>某些工具的输出体积很大且只在当前任务里有意义
/// （例如技能说明正文）。写进会话历史后，它会在后续每一轮持续占用上下文，
/// 与滚动摘要的成本互相放大。</para>
/// <para><b>缺省行为：</b>未实现本接口的工具，观测照常写入会话历史。</para>
/// <para><b>约束：</b>临时观测在会话历史中以占位说明代替，
/// 因此工具调用与结果的配对关系不受影响，模型仍能按需重新获取内容。</para>
/// <para><b>线程安全：</b>实现必须允许并发调用。</para>
/// </remarks>
public interface ITransientObservationTool
{
    /// <summary>
    /// 获取该工具的观测是否只在本次任务内有效。
    /// </summary>
    /// <returns>为 <see langword="true"/> 时观测不写入会话历史。</returns>
    bool KeepsObservationTransient { get; }
}
