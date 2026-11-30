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
}
