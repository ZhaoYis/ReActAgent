namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一次工具调用的执行结果。
/// </summary>
public sealed record ToolResult
{
    /// <summary>
    /// 获取本次结果所回应的工具调用标识。
    /// </summary>
    public required string ToolCallId { get; init; }

    /// <summary>
    /// 获取结果文本内容。
    /// </summary>
    /// <remarks>
    /// 失败时内容为面向模型的错误说明，应包含足够的上下文以便模型调整下一次调用。
    /// </remarks>
    public required string Content { get; init; }

    /// <summary>
    /// 获取本次执行是否失败。
    /// </summary>
    /// <remarks>
    /// 失败的结果同样会回填给模型，构成 ReAct 的自我纠正闭环，
    /// 因此执行失败不应抛出异常，而应返回 <see cref="IsError"/> 为 <see langword="true"/> 的结果。
    /// </remarks>
    public bool IsError { get; init; }

    /// <summary>
    /// 创建一条表示成功的工具结果。
    /// </summary>
    /// <param name="toolCallId">被回应的工具调用标识。</param>
    /// <param name="content">工具输出内容。</param>
    /// <returns>成功标记的工具结果。</returns>
    public static ToolResult Success(string toolCallId, string content) =>
        new() { ToolCallId = toolCallId, Content = content, IsError = false };

    /// <summary>
    /// 创建一条表示失败的工具结果。
    /// </summary>
    /// <param name="toolCallId">被回应的工具调用标识。</param>
    /// <param name="error">面向模型的错误说明。</param>
    /// <returns>失败标记的工具结果。</returns>
    public static ToolResult Failure(string toolCallId, string error) =>
        new() { ToolCallId = toolCallId, Content = error, IsError = true };
}
