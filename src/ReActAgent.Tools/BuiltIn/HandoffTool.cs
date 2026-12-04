using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 转交工具的参数。
/// </summary>
public sealed record HandoffParameters
{
    /// <summary>
    /// 获取要转交给的子代理名称。
    /// </summary>
    [Required]
    [Description("接管后续对话的子代理名称，取自工具说明中的可用子代理清单")]
    public string Target { get; init; } = string.Empty;

    /// <summary>
    /// 交给目标代理的交接说明。
    /// </summary>
    [Required]
    [Description("交接说明：目标代理接手时需要知道的上下文与后续任务")]
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// 把对话转交给另一个代理的工具。
/// </summary>
/// <remarks>
/// <para><b>作用：</b>与委派不同——委派是"问一句答一句"，
/// 转交是"把后续对话整体交给对方"。调用本工具后本轮立即结束，
/// 宿主把下一轮输入路由给目标代理。</para>
/// <para><b>副作用：</b>无。本工具本身只登记转交意图，不执行任何动作。</para>
/// <para><b>权限与路径约束：</b>只能转交给注册表中已登记的子代理。</para>
/// <para><b>失败条件：</b>目标代理不存在或交接说明为空时抛出
/// <see cref="ToolExecutionException"/>。</para>
/// </remarks>
[Tool]
public sealed class HandoffTool : ToolBase<HandoffParameters>, IToolRiskMetadata
{
    private readonly ISubAgentRegistry _registry;

    /// <summary>
    /// 使用给定的子代理注册表初始化工具。
    /// </summary>
    /// <param name="registry">子代理注册表。</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> 为 <see langword="null"/> 时抛出。</exception>
    public HandoffTool(ISubAgentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _registry = registry;
    }

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "handoff_to_agent";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "把后续对话整体转交给另一个代理：当你判断用户的需求应由对方继续处理时调用。"
        + $"可转交的代理：{DescribeAgents()}。"
        + "调用后本轮即结束，对方会在下一轮接手。";

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>转交不改变外部状态，恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.ReadOnly;

    /// <summary>
    /// 登记转交意图。
    /// </summary>
    /// <param name="parameters">工具参数，包含目标代理与交接说明。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>带转交目标的结果。</returns>
    /// <exception cref="ToolExecutionException">目标代理不存在或交接说明为空时抛出。</exception>
    protected override Task<string> ExecuteAsync(HandoffParameters parameters, CancellationToken ct)
    {
        var target = parameters.Target?.Trim();

        if (string.IsNullOrEmpty(target))
        {
            throw new ToolExecutionException("转交目标不能为空。", null) { ToolName = Name };
        }

        var message = parameters.Message?.Trim();

        if (string.IsNullOrEmpty(message))
        {
            throw new ToolExecutionException("交接说明不能为空。", null) { ToolName = Name };
        }

        try
        {
            _registry.Resolve(target);
        }
        catch (ToolNotFoundException ex)
        {
            throw new ToolExecutionException(ex.Message, ex) { ToolName = Name };
        }

        // 内容即交接说明：它会作为观测回填，也是给用户看的一句话。
        return Task.FromResult(message);
    }

    /// <summary>
    /// 执行一次转交登记，返回带转交目标的结果。
    /// </summary>
    /// <param name="call">工具调用。</param>
    /// <param name="parameters">已解析的参数。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>带 <see cref="ToolResult.HandoffTarget"/> 的结果。</returns>
    /// <exception cref="ToolExecutionException">目标代理不存在或交接说明为空时抛出。</exception>
    protected override async Task<ToolResult> ExecuteCoreAsync(
        ToolCall call,
        HandoffParameters parameters,
        CancellationToken ct)
    {
        var content = await ExecuteAsync(parameters, ct).ConfigureAwait(false);

        return new ToolResult
        {
            ToolCallId = call.Id,
            Content = content,
            HandoffTarget = parameters.Target?.Trim(),
        };
    }

    /// <summary>
    /// 生成可转交代理的清单文本。
    /// </summary>
    /// <returns>清单文本。</returns>
    private string DescribeAgents()
    {
        var agents = _registry.Agents;

        return agents.Count == 0
            ? "（无）"
            : string.Join("、", agents.Select(a => $"{a.Name}（{a.Description}）"));
    }
}
