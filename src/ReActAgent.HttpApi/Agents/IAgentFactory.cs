using ReActAgent.Abstractions;

namespace ReActAgent.HttpApi.Agents;

/// <summary>
/// 按请求创建 Agent 实例的端口。
/// </summary>
public interface IAgentFactory
{
    /// <summary>
    /// 创建一个 Agent 实例。
    /// </summary>
    /// <param name="trace">本次请求专属的轨迹输出目标；为 <see langword="null"/> 时不产生轨迹。</param>
    /// <returns>构造好的 Agent。</returns>
    IAgent Create(ITraceSink? trace = null);
}
