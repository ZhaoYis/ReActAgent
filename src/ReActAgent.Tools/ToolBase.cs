using System.Text.Json;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools;

/// <summary>
/// 提供了参数反序列化与 Schema 生成的工具基类。
/// </summary>
/// <typeparam name="TParameters">工具的参数类型。</typeparam>
/// <remarks>
/// 派生类只需实现名称、说明与具体的执行逻辑，参数解析由基类统一处理。
/// 参数反序列化失败时抛出 <see cref="ToolExecutionException"/>，
/// 由执行器转换为错误观测回喂模型。
/// </remarks>
public abstract class ToolBase<TParameters> : ITool
    where TParameters : class
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>
    /// 获取工具名称，全局唯一，建议使用 <c>snake_case</c>。
    /// </summary>
    public abstract string Name { get; }

    /// <summary>
    /// 获取工具用途说明，模型据此决定是否调用该工具。
    /// </summary>
    public abstract string Description { get; }

    /// <summary>
    /// 获取描述工具参数结构的 JSON Schema。
    /// </summary>
    public JsonElement ParametersSchema => ToolSchemaFactory.CreateSchema<TParameters>();

    /// <summary>
    /// 执行一次工具调用。
    /// </summary>
    /// <param name="call">待执行的调用请求，包含工具名与参数 JSON。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的执行。</param>
    /// <returns>执行结果。</returns>
    /// <exception cref="ToolExecutionException">参数无法解析或执行失败时抛出。</exception>
    public async Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(call);

        var parameters = ParseParameters(call.ArgumentsJson);

        return await ExecuteCoreAsync(call, parameters, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 执行工具的具体逻辑并构造结果。
    /// </summary>
    /// <param name="call">工具调用。</param>
    /// <param name="parameters">已解析的参数对象。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>工具执行结果。</returns>
    /// <remarks>
    /// 默认实现把 <see cref="ExecuteAsync(TParameters, CancellationToken)"/> 的文本
    /// 包成成功结果。需要携带额外结构化信息（例如转交目标）的工具应覆盖本方法。
    /// </remarks>
    protected virtual async Task<ToolResult> ExecuteCoreAsync(
        ToolCall call,
        TParameters parameters,
        CancellationToken ct)
    {
        var content = await ExecuteAsync(parameters, ct).ConfigureAwait(false);

        return ToolResult.Success(call.Id, content);
    }

    /// <summary>
    /// 执行工具的具体逻辑。
    /// </summary>
    /// <param name="parameters">已解析的参数对象。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的执行。</param>
    /// <returns>面向模型的执行结果文本。</returns>
    protected abstract Task<string> ExecuteAsync(TParameters parameters, CancellationToken ct);

    /// <summary>
    /// 把参数 JSON 解析为参数对象。
    /// </summary>
    /// <param name="argumentsJson">参数 JSON 文本。</param>
    /// <returns>参数对象；参数为空时返回默认实例。</returns>
    /// <exception cref="ToolExecutionException">参数不是合法 JSON 或与参数类型不匹配时抛出。</exception>
    protected virtual TParameters ParseParameters(string argumentsJson)
    {
        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            return Activator.CreateInstance<TParameters>();
        }

        try
        {
            return JsonSerializer.Deserialize<TParameters>(argumentsJson, SerializerOptions)
                ?? Activator.CreateInstance<TParameters>();
        }
        catch (JsonException ex)
        {
            throw new ToolExecutionException(
                $"工具 {Name} 的参数无法解析：{ex.Message}。请检查参数是否符合参数定义。", ex)
            {
                ToolName = Name,
            };
        }
    }
}
