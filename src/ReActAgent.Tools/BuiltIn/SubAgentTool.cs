using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 委派工具的参数。
/// </summary>
public sealed record DelegateParameters
{
    /// <summary>
    /// 获取要委派的子代理名称。
    /// </summary>
    [Required]
    [Description("子代理名称，取自工具说明中的可用子代理清单")]
    public string Agent { get; init; } = string.Empty;

    /// <summary>
    /// 要交给子代理的任务描述。
    /// </summary>
    [Required]
    [Description("交给子代理的完整任务描述，应包含必要的上下文与期望产出")]
    public string Task { get; init; } = string.Empty;
}

/// <summary>
/// 把任务委派给子代理的工具。
/// </summary>
/// <remarks>
/// <para><b>作用：</b>子代理有独立的策略、工具集与记忆。
/// 主代理只拿到子代理的最终答案作为观测，因此主循环无需任何改动。</para>
/// <para><b>副作用：</b>间接有——子代理可能调用任何工具。
/// 本工具按有副作用处理，会触发人工确认；宿主可对当前会话显式授权。</para>
/// <para><b>权限与路径约束：</b>只能委派给注册表中已登记的子代理，
/// 不接受任意代码或任意地址。</para>
/// <para><b>失败条件：</b>子代理不存在、任务描述为空或子代理执行失败时抛出
/// <see cref="ToolExecutionException"/>，由执行器转换为错误观测回喂模型。</para>
/// </remarks>
[Tool]
public sealed class SubAgentTool : ToolBase<DelegateParameters>, IToolRiskMetadata
{
    private readonly ISubAgentRegistry _registry;

    /// <summary>
    /// 使用给定的子代理注册表初始化工具。
    /// </summary>
    /// <param name="registry">子代理注册表。</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> 为 <see langword="null"/> 时抛出。</exception>
    public SubAgentTool(ISubAgentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _registry = registry;
    }

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "delegate_to_agent";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "把一个完整任务委派给专精的子代理执行，返回它的最终结论。"
        + $"可用子代理：{DescribeAgents()}。"
        + "只委派需要专门知识或独立上下文的子任务；简单问题自己回答。";

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>子代理可能产生副作用，恒为 <see cref="ToolRisk.Mutating"/>。</returns>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.Mutating;

    /// <summary>
    /// 执行一次委派。
    /// </summary>
    /// <param name="parameters">工具参数，包含子代理名称与任务描述。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>子代理的最终答案。</returns>
    /// <exception cref="ToolExecutionException">子代理不存在、任务描述为空或子代理执行失败时抛出。</exception>
    protected override async Task<string> ExecuteAsync(DelegateParameters parameters, CancellationToken ct)
    {
        var name = parameters.Agent?.Trim();

        if (string.IsNullOrEmpty(name))
        {
            throw new ToolExecutionException("子代理名称不能为空。", null) { ToolName = Name };
        }

        var task = parameters.Task?.Trim();

        if (string.IsNullOrEmpty(task))
        {
            throw new ToolExecutionException("任务描述不能为空。", null) { ToolName = Name };
        }

        IAgent agent;

        try
        {
            agent = _registry.Resolve(name);
        }
        catch (ToolNotFoundException ex)
        {
            throw new ToolExecutionException(ex.Message, ex) { ToolName = Name };
        }

        try
        {
            // 每次委派都用全新会话：子代理不应继承上一次委派的上下文。
            var result = await agent.RunAsync(task, ct).ConfigureAwait(false);

            return string.IsNullOrWhiteSpace(result.Content)
                ? $"子代理 '{name}' 没有给出结论。"
                : result.Content;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ToolExecutionException($"子代理 '{name}' 执行失败：{ex.Message}", ex) { ToolName = Name };
        }
    }

    /// <summary>
    /// 生成可用子代理的清单文本。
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
