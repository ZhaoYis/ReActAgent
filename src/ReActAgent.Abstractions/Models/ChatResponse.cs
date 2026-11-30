namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示模型对一次补全请求的完整响应。
/// </summary>
public sealed record ChatResponse
{
    /// <summary>
    /// 获取模型生成的文本内容。
    /// </summary>
    /// <remarks>
    /// 当模型仅发起工具调用而未附带文本时，该值为空字符串。
    /// </remarks>
    public required string Content { get; init; }

    /// <summary>
    /// 获取模型请求的工具调用集合；本次回复不调用工具时为空集合。
    /// </summary>
    public IReadOnlyList<ToolCall> ToolCalls { get; init; } = [];

    /// <summary>
    /// 获取模型停止生成的原因。
    /// </summary>
    public FinishReason? FinishReason { get; init; }

    /// <summary>
    /// 获取本次调用的 token 消耗量；服务端未返回时为 <see langword="null"/>。
    /// </summary>
    public TokenUsage? Usage { get; init; }

    /// <summary>
    /// 获取实际完成本次响应的模型标识。
    /// </summary>
    public string? Model { get; init; }

    /// <summary>
    /// 获取服务端分配的响应标识，用于问题排查与链路追踪。
    /// </summary>
    public string? ResponseId { get; init; }
}
