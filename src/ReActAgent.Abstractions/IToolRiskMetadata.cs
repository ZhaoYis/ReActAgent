namespace ReActAgent.Abstractions;

using ReActAgent.Abstractions.Models;

/// <summary>
/// 抽象工具自报风险等级的可选接口。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现必须按"这次调用的实际参数"给出风险等级，
/// 而不是按工具名一刀切：同一个工具的不同参数可能风险完全不同
/// （例如 HTTP 工具的 GET 与 POST）。</para>
/// <para><b>缺省行为：</b>未实现本接口的工具一律按
/// <see cref="ToolRisk.Mutating"/> 处理——宁可多问一次，也不放过未知工具。</para>
/// <para><b>线程安全：</b>实现必须允许并发调用。</para>
/// </remarks>
public interface IToolRiskMetadata
{
    /// <summary>
    /// 获取指定调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>风险等级。</returns>
    ToolRisk GetRisk(ToolCall call);
}
