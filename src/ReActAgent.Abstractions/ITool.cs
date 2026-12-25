using System.Text.Json;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象一个可被模型调用的工具。
/// </summary>
public interface ITool
{
    /// <summary>
    /// 获取工具名称，全局唯一，建议使用 <c>snake_case</c>。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 获取工具用途说明，模型据此决定是否调用该工具。
    /// </summary>
    /// <remarks>
    /// 说明应包含：能做什么、不能做什么、典型调用场景。
    /// </remarks>
    string Description { get; }

    /// <summary>
    /// 获取工具当前是否可用。
    /// </summary>
    /// <remarks>
    /// 取值在进程生命周期内不变：注册表据此决定工具是否进入清单。
    /// </remarks>
    bool IsAvailable { get; }

    /// <summary>
    /// 获取描述工具参数结构的 JSON Schema。
    /// </summary>
    /// <remarks>
    /// 应为 JSON Schema 的 <c>object</c> 类型，包含 <c>properties</c> 与 <c>required</c>。
    /// </remarks>
    JsonElement ParametersSchema { get; }

    /// <summary>
    /// 执行一次工具调用。
    /// </summary>
    /// <param name="call">待执行的调用请求，包含工具名与参数 JSON。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的执行。</param>
    /// <returns>执行结果；失败时返回 <see cref="ToolResult.IsError"/> 为 <see langword="true"/> 的结果，或直接抛出异常由执行器转换。</returns>
    Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default);
}
