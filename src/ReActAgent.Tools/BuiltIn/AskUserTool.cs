using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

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
}

/// <summary>
/// 向用户提问、等待人工输入的工具。
/// </summary>
/// <remarks>
/// <para><b>作用：</b>模型在信息不足时主动向用户提问。
/// 提问会中断当前推理：Agent 进入挂起状态，
/// 宿主收集到回答后通过 <c>ResumeAsync</c> 传回，推理从挂起点继续。</para>
/// <para><b>副作用：</b>无。不读写文件、不发起网络请求、不执行进程。</para>
/// <para><b>失败条件：</b>问题为空时抛出 <see cref="ToolExecutionException"/>。</para>
/// <para><b>限制：</b>本工具只适用于支持挂起/恢复的宿主；
/// 不支持时提问会被转成错误观测，模型需要自行换一种提问方式。</para>
/// </remarks>
[Tool]
public sealed class AskUserTool : ToolBase<AskUserParameters>, IToolRiskMetadata
{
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
        + "不要用它确认已知信息，也不要连续提问超过一次。";

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>提问不改变任何外部状态，恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    /// <remarks>
    /// 声明为只读是必要的：未声明风险等级的工具一律按有副作用处理，
    /// 会被拦在人工确认环节——而提问本身正是要等人回答。
    /// </remarks>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.ReadOnly;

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

        throw new UserInputRequiredException(question);
    }
}
