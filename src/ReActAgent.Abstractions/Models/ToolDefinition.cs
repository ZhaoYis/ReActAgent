using System.Text.Json;

namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述一个可供模型调用的工具。
/// </summary>
public sealed record ToolDefinition
{
    /// <summary>
    /// 获取工具类型标识；当前协议仅支持 <c>function</c>。
    /// </summary>
    public string Type { get; init; } = "function";

    /// <summary>
    /// 获取工具的函数定义。
    /// </summary>
    public required ToolFunctionDefinition Function { get; init; }
}

/// <summary>
/// 描述一个函数型工具的名称、说明与参数结构。
/// </summary>
public sealed record ToolFunctionDefinition
{
    /// <summary>
    /// 获取工具名称，全局唯一，建议使用 <c>snake_case</c>。
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// 获取工具用途说明，模型据此决定何时调用该工具。
    /// </summary>
    /// <remarks>
    /// 说明质量直接决定调用准确率，应写明能力边界与典型场景。
    /// </remarks>
    public required string Description { get; init; }

    /// <summary>
    /// 获取描述参数结构的 JSON Schema。
    /// </summary>
    /// <remarks>
    /// 该值由 <c>JsonDocument.RootElement</c> 派生时会随文档释放而失效，
    /// 因此必须使用 <c>Clone()</c> 取得独立副本后再传入。
    /// </remarks>
    public required JsonElement Parameters { get; init; }
}
