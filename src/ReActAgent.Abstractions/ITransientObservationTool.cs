namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象"观测只在本次任务内有效"的可选接口。
/// </summary>
public interface ITransientObservationTool
{
    /// <summary>
    /// 获取该工具的观测是否只在本次任务内有效。
    /// </summary>
    /// <returns>为 <see langword="true"/> 时观测不写入会话历史。</returns>
    bool KeepsObservationTransient { get; }
}
