using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 向用户提问的工具参数。
/// </summary>
public sealed record AskUserParameters
{
    /// <summary>
    /// 获取要问用户的问题。
    /// </summary>
    [Required]
    [Description("要向用户提出的问题，应具体且可以用一句话回答")]
    public string Question { get; init; } = string.Empty;

    /// <summary>
    /// 获取可选方案；为空表示用户使用自由文本回答。
    /// </summary>
    [Description("供用户选择的方案列表；最多 8 项，选项值与展示文字相同")]
    public IReadOnlyList<string> Options { get; init; } = [];
}

/// <summary>
/// 向用户提问、等待人工输入的工具。
/// </summary>
[Tool]
public sealed class AskUserTool : ToolBase<AskUserParameters>, IToolRiskMetadata
{
    private readonly ToolOptions _options;

    /// <summary>
    /// 使用给定的工具配置初始化工具。
    /// </summary>
    /// <param name="options">
    /// 工具配置；提供追问开关。为 <see langword="null"/> 时沿用默认配置。
    /// </param>
    public AskUserTool(IOptions<ToolOptions>? options = null)
    {
        _options = options?.Value ?? new ToolOptions();
    }

    /// <summary>
    /// 获取工具当前是否可用。
    /// </summary>
    /// <remarks>
    /// 追问工具默认开启；宿主可以关掉它，让 Agent 不再向用户提问。
    /// </remarks>
    public override bool IsAvailable => _options.EnableAskUserTool;

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "ask_user";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "当缺少必要信息且无法从上下文中推断时，向用户提问。"
        + "问题会被转交给宿主，由用户回答后继续执行。"
        + "可提供有限方案供用户选择；不要用它确认已知信息，也不要连续提问超过一次。";

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>提问不改变任何外部状态，恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    /// <remarks>
    /// 声明为只读是必要的：未声明风险等级的工具一律按有副作用处理，
    /// 会被拦在人工确认环节——而提问本身正是要等人回答。
    /// </remarks>
    public ToolRisk GetRisk(ToolCall call)
    {
        return ToolRisk.ReadOnly;
    }

    /// <summary>
    /// 抛出需要人工输入的异常，交由 Agent 进入挂起状态。
    /// </summary>
    /// <param name="parameters">工具参数，包含要问的问题。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>不会正常返回：总是抛出 <see cref="UserInputRequiredException"/>。</returns>
    /// <exception cref="UserInputRequiredException">总是抛出，携带要问的问题。</exception>
    /// <exception cref="ToolExecutionException">问题为空时抛出。</exception>
    protected override Task<string> ExecuteAsync(AskUserParameters parameters, CancellationToken ct)
    {
        var question = parameters.Question?.Trim();

        if (string.IsNullOrEmpty(question))
        {
            throw new ToolExecutionException("问题不能为空。", null) { ToolName = Name };
        }

        var options = parameters.Options
            .Where(option => !string.IsNullOrWhiteSpace(option))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (options.Length == 1 || options.Length > 8)
        {
            throw new ToolExecutionException("选择方案必须为空或包含 2 到 8 个不同选项。", null) { ToolName = Name };
        }

        throw new UserInputRequiredException(
            question,
            options: options
                .Select(option => new PendingInteractionOption { Value = option, Label = option })
                .ToArray());
    }
}
