using System.Text.Json;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Eval;

/// <summary>
/// 离线自检用的回显工具。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>无。只把收到的参数原样返回，不触碰文件、网络或进程。</para>
/// <para><b>失败条件：</b>不抛异常——任何输入都返回成功。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public sealed class EvalEchoTool : ITool, IToolRiskMetadata
{
    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public string Name => "echo";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public string Description => "回显传入的 text 参数，用于离线评测自检。";

    /// <summary>
    /// 获取工具当前是否可用。
    /// </summary>
    public bool IsAvailable => true;

    /// <summary>
    /// 获取描述工具参数结构的 JSON Schema。
    /// </summary>
    public JsonElement ParametersSchema => JsonDocument.Parse(
            """{"type":"object","properties":{"text":{"type":"string"}},"required":["text"]}""")
        .RootElement.Clone();

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>回显不改变任何状态，恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    public ToolRisk GetRisk(ToolCall call)
    {
        return ToolRisk.ReadOnly;
    }

    /// <summary>
    /// 回显调用参数。
    /// </summary>
    /// <param name="call">工具调用。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>以参数 JSON 作为内容的结果。</returns>
    public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(call);

        return Task.FromResult(ToolResult.Success(call.Id, call.ArgumentsJson));
    }
}
