namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示模型发起的一次工具调用请求。
/// </summary>
public sealed record ToolCall
{
    /// <summary>
    /// 获取本次调用的唯一标识，用于把执行结果关联回该请求。
    /// </summary>
    /// <remarks>
    /// 在原生 function calling 模式下该值由服务端生成并原样回传；
    /// 在文本模式下由本地解析器生成，必须保证在单次对话内唯一。
    /// </remarks>
    public required string Id { get; init; }

    /// <summary>
    /// 获取被调用的工具名称，需与 <see cref="ITool.Name"/> 完全一致。
    /// </summary>
    public required string FunctionName { get; init; }

    /// <summary>
    /// 获取工具参数的原始 JSON 文本。
    /// </summary>
    /// <remarks>
    /// 参数保留为原始 JSON 文本，不做 <c>JsonElement</c> 往返：
    /// 流式分片可以逐段拼接，且不引入精度损失与转义差异。
    /// 需要读取参数时再按需解析。
    /// </remarks>
    public required string ArgumentsJson { get; init; }
}
