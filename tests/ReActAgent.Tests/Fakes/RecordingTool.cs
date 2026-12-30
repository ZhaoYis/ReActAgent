using System.Text.Json;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tests.Fakes;

/// <summary>
/// 记录调用过程的测试工具。
/// </summary>
public sealed class RecordingTool : ITool, IToolRiskMetadata
{
    /// <summary>
    /// 获取已收到的调用请求。
    /// </summary>
    public List<ToolCall> Calls { get; } = [];

    /// <summary>
    /// 获取或设置执行时返回的内容；为 <see langword="null"/> 时返回默认文本。
    /// </summary>
    public string? Result { get; set; }

    /// <summary>
    /// 获取或设置执行时抛出的异常；为 <see langword="null"/> 时正常返回。
    /// </summary>
    public Exception? Failure { get; set; }

    /// <summary>
    /// 获取或设置工具名称。
    /// </summary>
    public string ToolName { get; set; } = "echo";

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public string Name => ToolName;

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public string Description => "回显传入参数的测试工具。";

    /// <summary>
    /// 获取工具当前是否可用。
    /// </summary>
    public bool IsAvailable => true;

    /// <summary>
    /// 获取描述工具参数结构的 JSON Schema。
    /// </summary>
    public JsonElement ParametersSchema => JsonDocument
        .Parse("""{"type":"object","properties":{"text":{"type":"string"}},"required":["text"]}""").RootElement.Clone();

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>回显工具不改变外部状态，恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    public ToolRisk GetRisk(ToolCall call)
    {
        return ToolRisk.ReadOnly;
    }

    /// <summary>
    /// 记录调用并返回预设结果。
    /// </summary>
    public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
    {
        Calls.Add(call);

        if (Failure is not null)
        {
            throw Failure;
        }

        return Task.FromResult(ToolResult.Success(call.Id, Result ?? call.ArgumentsJson));
    }
}
