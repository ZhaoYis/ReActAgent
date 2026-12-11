namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示流式响应中一次工具调用的增量片段。
/// </summary>
public sealed record ToolCallDelta
{
    /// <summary>
    /// 获取该分片所属工具调用在本次响应中的序号，用于跨分片聚合。
    /// </summary>
    public required int Index { get; init; }

    /// <summary>
    /// 获取工具调用标识；仅首个分片携带，其余分片通常为 <see langword="null"/>。
    /// </summary>
    public string? Id { get; init; }

    /// <summary>
    /// 获取被调用的工具名称；通常仅首个分片携带。
    /// </summary>
    public string? FunctionName { get; init; }

    /// <summary>
    /// 获取参数 JSON 的增量片段；为空表示本次分片未携带参数。
    /// </summary>
    public string? ArgumentsDelta { get; init; }
}
