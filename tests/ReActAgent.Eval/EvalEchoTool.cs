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
    /// <inheritdoc />
    public string Name => "echo";

    /// <inheritdoc />
    public string Description => "回显传入的 text 参数，用于离线评测自检。";

    /// <inheritdoc />
    public JsonElement ParametersSchema => JsonDocument.Parse(
        """{"type":"object","properties":{"text":{"type":"string"}},"required":["text"]}""")
        .RootElement.Clone();

    /// <inheritdoc />
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.ReadOnly;

    /// <inheritdoc />
    public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(call);

        return Task.FromResult(ToolResult.Success(call.Id, call.ArgumentsJson));
    }
}
