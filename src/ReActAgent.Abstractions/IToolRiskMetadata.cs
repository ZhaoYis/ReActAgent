namespace ReActAgent.Abstractions;

using ReActAgent.Abstractions.Models;

/// <summary>
/// 抽象工具自报风险等级的可选接口。
/// </summary>
public interface IToolRiskMetadata
{
    /// <summary>
    /// 获取指定调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>风险等级。</returns>
    ToolRisk GetRisk(ToolCall call);
}
