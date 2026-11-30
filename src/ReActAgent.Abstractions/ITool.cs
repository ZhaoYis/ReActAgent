using System.Text.Json;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象一个可被模型调用的工具。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现必须在 <see cref="Description"/> 中写明能力边界，
/// 在 <see cref="ParametersSchema"/> 中准确描述参数，
/// 并在 XML 文档中声明副作用（是否写文件、执行进程、发起网络请求）。</para>
/// <para><b>幂等性：</b>由实现自行声明；具备副作用的工具重复执行会产生不同结果。</para>
/// <para><b>失败语义：</b>实现可以抛出异常，异常会被执行器捕获并转换为错误观测回喂模型；
/// 实现不得吞掉异常后返回空结果。</para>
/// <para><b>线程安全：</b>实现必须允许同一实例被并发调用。</para>
/// </remarks>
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
