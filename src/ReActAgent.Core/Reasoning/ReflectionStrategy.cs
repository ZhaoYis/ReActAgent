using System.Text;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 在给出最终答案前做一次自我检查的推理策略。
/// </summary>
/// <remarks>
/// <para><b>作用：</b>模型自认为完成时，先让它用自己的标准复核一遍答案；
/// 复核发现问题则给出改进后的答案。相当于给"答完就交"加一道自检。</para>
/// <para><b>代价：</b>每次收敛多一次模型调用。默认关闭，
/// 只在答案质量比成本更重要的场景开启。</para>
/// <para><b>提示词格式：</b>自检请求使用固定的两段标记——
/// <c>## 评审</c> 与 <c>## 改进答案</c>；模型只填评审段时沿用原答案。</para>
/// <para><b>失败语义：</b>自检请求失败时沿用原答案，不让自检把整次任务带崩。</para>
/// </remarks>
public sealed class ReflectionStrategy : IReasoningStrategy
{
    /// <summary>
    /// 评审段落的标记。
    /// </summary>
    public const string ReviewMarker = "## 评审";

    /// <summary>
    /// 改进答案段落的标记。
    /// </summary>
    public const string ImprovedAnswerMarker = "## 改进答案";

    private readonly IReasoningStrategy _inner;
    private readonly IChatModel _model;
    private readonly AgentOptions _options;
    private readonly ILogger<ReflectionStrategy> _logger;

    /// <summary>
    /// 使用给定的内部策略与模型客户端初始化。
    /// </summary>
    /// <param name="inner">实际产出行动的策略。</param>
    /// <param name="model">模型客户端；用于发起自检请求。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public ReflectionStrategy(
        IReasoningStrategy inner,
        IChatModel model,
        AgentOptions options,
        ILogger<ReflectionStrategy>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(options);

        _inner = inner;
        _model = model;
        _options = options;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ReflectionStrategy>.Instance;
    }

    /// <summary>
    /// 在内部策略产出最终答案后追加一次自检。
    /// </summary>
    /// <param name="context">推理上下文；自检请求从中取原始任务。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>
    /// 推理结果；自检给出改进建议时，最终答案替换为改进后的版本。
    /// </returns>
    /// <exception cref="Abstractions.Exceptions.ModelInvocationException">
    /// 模型调用失败且重试耗尽时抛出；自检自身的失败不会上抛。
    /// </exception>
    public async Task<ReasoningStep> NextStepAsync(ReasoningContext context, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var step = await _inner.NextStepAsync(context, ct).ConfigureAwait(false);

        if (step.Kind != ReasoningStepKind.FinalAnswer || string.IsNullOrWhiteSpace(step.FinalAnswer))
        {
            return step;
        }

        var improved = await ReflectAsync(context, step.FinalAnswer!, ct).ConfigureAwait(false);

        if (improved is null || string.Equals(improved, step.FinalAnswer, StringComparison.Ordinal))
        {
            return step;
        }

        _logger.LogInformation("自检发现答案可改进，已采用改进后的版本。");

        return step with { FinalAnswer = improved };
    }

    /// <summary>
    /// 发起一次自检并返回改进后的答案。
    /// </summary>
    /// <param name="context">推理上下文。</param>
    /// <param name="answer">候选答案。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>改进后的答案；无需改进或自检失败时返回 <see langword="null"/>。</returns>
    private async Task<string?> ReflectAsync(ReasoningContext context, string answer, CancellationToken ct)
    {
        var task = FindTask(context.Messages);

        var request = new ChatRequest
        {
            Messages =
            [
                ChatMessage.System(
                    "你是一名严格的审稿人。检查下面这份答案是否真正完成了任务。"
                    + $"输出两段：先写'{ReviewMarker}'并说明问题（没有问题就写'无'），"
                    + $"再写'{ImprovedAnswerMarker}'并给出改进后的完整答案。"),
                ChatMessage.User($"任务：\n{task}\n\n待检查的答案：\n{answer}"),
            ],
            Temperature = _options.Temperature,
            MaxTokens = _options.MaxTokens,
            Stream = false,
        };

        string content;

        try
        {
            var response = await _model.CompleteAsync(request, ct).ConfigureAwait(false);
            content = response.Content;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 自检是增强项：失败不应让整次任务失败。
            _logger.LogWarning(ex, "自检请求失败，沿用原答案。");
            return null;
        }

        return ParseImprovedAnswer(content);
    }

    /// <summary>
    /// 从自检回复中解析改进后的答案。
    /// </summary>
    /// <param name="content">自检回复文本。</param>
    /// <returns>改进后的答案；没有改进内容时返回 <see langword="null"/>。</returns>
    private static string? ParseImprovedAnswer(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var improvedIndex = content.IndexOf(ImprovedAnswerMarker, StringComparison.Ordinal);

        if (improvedIndex < 0)
        {
            return null;
        }

        var improved = content[(improvedIndex + ImprovedAnswerMarker.Length)..].Trim();

        return improved.Length == 0 ? null : improved;
    }

    /// <summary>
    /// 从历史中找出本次任务的用户输入。
    /// </summary>
    /// <param name="messages">消息历史。</param>
    /// <returns>用户输入文本；找不到时返回空字符串。</returns>
    private static string FindTask(IReadOnlyList<ChatMessage> messages)
    {
        for (var i = messages.Count - 1; i >= 0; i--)
        {
            if (messages[i].Role == ChatRole.User)
            {
                return messages[i].Content;
            }
        }

        return string.Empty;
    }
}
