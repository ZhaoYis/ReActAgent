using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象把 token 用量换算为费用的能力。
/// </summary>
public interface ICostEstimator
{
    /// <summary>
    /// 估算一次执行的费用。
    /// </summary>
    /// <param name="usage">token 用量。</param>
    /// <param name="modelName">模型标识；为空或未知时返回 <see langword="null"/>。</param>
    /// <returns>估算费用（美元）；无法估算时返回 <see langword="null"/>。</returns>
    decimal? Estimate(TokenUsage? usage, string? modelName);
}
