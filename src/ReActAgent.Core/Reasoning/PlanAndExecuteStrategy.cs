using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 先产出计划、再逐步执行的推理策略。
/// </summary>
/// <remarks>
/// <para><b>作用：</b>把"想到哪做到哪"变成"先想清楚再动手"。
/// 第一轮要求模型写出编号计划，之后每轮把当前计划与已完成步数告知模型，
/// 让它按计划推进。</para>
/// <para><b>计划存放位置：</b>计划写在对话历史里（模型输出的思考文本），
/// 因此本策略**无状态**：它每轮从历史中重新推导计划与进度，
/// 同一实例可安全并发用于多个会话。</para>
/// <para><b>提示词格式：</b>依赖模型在思考文本中写出以 <c>## 计划</c> 开头的段落；
/// 计划格式不被解析成结构，只统计编号行数以判断还剩几步。</para>
/// <para><b>失败语义：</b>模型没给出计划时按"尚无计划"处理，
/// 下一轮继续要求它给计划，不报错。</para>
/// </remarks>
public sealed class PlanAndExecuteStrategy : IReasoningStrategy
{
    /// <summary>
    /// 计划段落的标记。
    /// </summary>
    /// <remarks>
    /// 模型只需在思考文本里写出这个标记开头的一段，就能被识别为计划。
    /// 标记固定，模型输出格式随之稳定。
    /// </remarks>
    public const string PlanMarker = "## 计划";

    private readonly IReasoningStrategy _inner;

    /// <summary>
    /// 使用给定的内部策略初始化。
    /// </summary>
    /// <param name="inner">实际产出行动的策略（原生工具调用或文本协议）。</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> 为 <see langword="null"/> 时抛出。</exception>
    public PlanAndExecuteStrategy(IReasoningStrategy inner)
    {
        ArgumentNullException.ThrowIfNull(inner);

        _inner = inner;
    }

    /// <summary>
    /// 在内部策略之上追加"先计划再执行"的指令。
    /// </summary>
    /// <param name="context">推理上下文；本实现从中读取已有计划与进度。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>内部策略产出的推理结果。</returns>
    /// <exception cref="Abstractions.Exceptions.ModelInvocationException">
    /// 模型调用失败时抛出。
    /// </exception>
    public async Task<ReasoningStep> NextStepAsync(ReasoningContext context, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var plan = FindPlan(context.Messages);
        var instruction = plan.HasValue
            ? BuildExecutionInstruction(plan.Value)
            : BuildPlanningInstruction();

        return await _inner
            .NextStepAsync(context with { Instruction = instruction }, ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 从历史中找出最近一次计划及其后的执行进度。
    /// </summary>
    /// <param name="messages">消息历史。</param>
    /// <returns>找到计划时返回计划文本与已完成步数；否则返回 <see langword="null"/>。</returns>
    private static (string Plan, int Completed)? FindPlan(IReadOnlyList<ChatMessage> messages)
    {
        for (var i = messages.Count - 1; i >= 0; i--)
        {
            var message = messages[i];

            if (message.Role != ChatRole.Assistant || message.Content is null)
            {
                continue;
            }

            var index = message.Content.IndexOf(PlanMarker, StringComparison.Ordinal);

            if (index < 0)
            {
                continue;
            }

            var plan = message.Content[index..];
            var completed = 0;

            // 计划之后的每一次工具调用算作完成了一步。
            for (var j = i + 1; j < messages.Count; j++)
            {
                if (messages[j].Role == ChatRole.Assistant && messages[j].ToolCalls.Count > 0)
                {
                    completed++;
                }
            }

            return (plan, completed);
        }

        return null;
    }

    /// <summary>
    /// 生成"先给计划"的指令。
    /// </summary>
    /// <returns>指令文本。</returns>
    private static string BuildPlanningInstruction() =>
        $"请先给出执行计划：以'{PlanMarker}'开头，用编号列出本任务要做的步骤；"
        + "然后立刻执行第一步。计划要具体到可执行的动作。";

    /// <summary>
    /// 生成"按计划继续"的指令。
    /// </summary>
    /// <param name="plan">当前计划及其进度。</param>
    /// <returns>指令文本。</returns>
    private static string BuildExecutionInstruction((string Plan, int Completed) plan)
    {
        var total = CountSteps(plan.Plan);
        var completed = plan.Completed;

        if (total > 0 && completed >= total)
        {
            return $"当前计划已全部执行（{completed}/{total}）：\n{plan.Plan}\n请给出最终答案。";
        }

        return $"当前计划（已完成 {completed} 步）：\n{plan.Plan}\n请继续执行下一步。";
    }

    /// <summary>
    /// 统计计划中的编号步骤数。
    /// </summary>
    /// <param name="plan">计划文本。</param>
    /// <returns>步骤数；无法识别时返回 0。</returns>
    private static int CountSteps(string plan)
    {
        var count = 0;

        foreach (var line in plan.Split('\n'))
        {
            var trimmed = line.TrimStart();

            if (trimmed.Length == 0)
            {
                continue;
            }

            // 形如 "1. xxx" 或 "1) xxx" 的行算一步。
            var index = 0;

            while (index < trimmed.Length && char.IsDigit(trimmed[index]))
            {
                index++;
            }

            if (index > 0 && index < trimmed.Length && (trimmed[index] == '.' || trimmed[index] == ')'))
            {
                count++;
            }
        }

        return count;
    }
}
