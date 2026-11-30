namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示流式响应中的一个增量片段。
/// </summary>
public sealed record ChatResponseChunk
{
    /// <summary>
    /// 获取本次增量携带的文本内容；本次片段不含正文时为空字符串。
    /// </summary>
    public string ContentDelta { get; init; } = string.Empty;

    /// <summary>
    /// 获取本次增量携带的工具调用分片集合。
    /// </summary>
    /// <remarks>
    /// 分片需按 <see cref="ToolCallDelta.Index"/> 跨片段聚合后才能还原出完整的工具调用。
    /// </remarks>
    public IReadOnlyList<ToolCallDelta> ToolCallDeltas { get; init; } = [];

    /// <summary>
    /// 获取停止生成原因；通常仅在最后一个片段出现。
    /// </summary>
    public FinishReason? FinishReason { get; init; }

    /// <summary>
    /// 获取本次调用的 token 消耗量；服务端仅在流式末尾返回时才有值。
    /// </summary>
    public TokenUsage? Usage { get; init; }
}
