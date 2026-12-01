namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述一次模型调用的 token 消耗量。
/// </summary>
public sealed record TokenUsage
{
    /// <summary>
    /// 获取输入（提示词）部分的 token 数量。
    /// </summary>
    public int PromptTokens { get; init; }

    /// <summary>
    /// 获取输出（补全）部分的 token 数量。
    /// </summary>
    public int CompletionTokens { get; init; }

    /// <summary>
    /// 获取本次调用合计消耗的 token 数量。
    /// </summary>
    public int TotalTokens { get; init; }

    /// <summary>
    /// 获取命中服务端缓存的输入 token 数量；服务端未提供该统计时为 0。
    /// </summary>
    /// <remarks>
    /// 缓存命中的 token 仍计入 <see cref="PromptTokens"/>，此字段只是其中的细分部分。
    /// </remarks>
    public int CacheReadTokens { get; init; }

    /// <summary>
    /// 获取写入服务端缓存的输入 token 数量；服务端未提供该统计时为 0。
    /// </summary>
    public int CacheWriteTokens { get; init; }

    /// <summary>
    /// 获取模型产出的推理 token 数量；服务端未提供该统计时为 0。
    /// </summary>
    public int ReasoningTokens { get; init; }
}
