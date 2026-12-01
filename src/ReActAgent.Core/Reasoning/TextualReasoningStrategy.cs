using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Reasoning.Textual;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 基于经典文本协议（Thought/Action/Observation）的推理策略。
/// </summary>
/// <remarks>
/// <para><b>提示词格式：</b>依赖 <c>Thought:</c> / <c>Action:</c> / <c>Action Input:</c> /
/// <c>Final Answer:</c> 四个关键字，具体格式由 <c>ReActPromptBuilder</c> 在系统提示词中给出。</para>
/// <para><b>适用模型能力：</b>面向不支持 function calling 的模型；
/// 参数需要从自然语言中解析，因此对脏输出的容忍度要求更高。</para>
/// <para><b>解析失败的降级：</b>模型既未给出 Action 也未给出 Final Answer 时，
/// 返回 <see cref="ReasoningStepKind.Unknown"/>，由 Agent 回填一条格式纠正提示后继续下一轮。</para>
/// </remarks>
public sealed class TextualReasoningStrategy : IReasoningStrategy
{
    private readonly IChatModel _model;
    private readonly AgentOptions _options;
    private readonly ILogger<TextualReasoningStrategy> _logger;

    /// <summary>
    /// 使用给定的模型客户端与运行参数初始化策略。
    /// </summary>
    /// <param name="model">模型客户端。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public TextualReasoningStrategy(IChatModel model, AgentOptions options, ILogger<TextualReasoningStrategy>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(options);

        _model = model;
        _options = options;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<TextualReasoningStrategy>.Instance;
    }

    /// <summary>
    /// 基于当前上下文推导下一步行动。
    /// </summary>
    /// <param name="context">推理上下文，包含消息历史、可用工具与增量回调。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的推理。</param>
    /// <returns>本次推理的产出。</returns>
    /// <exception cref="Abstractions.Exceptions.ModelInvocationException">模型调用失败时抛出。</exception>
    /// <exception cref="Abstractions.Exceptions.ProtocolException">响应无法解析为约定协议结构时抛出。</exception>
    public async Task<ReasoningStep> NextStepAsync(ReasoningContext context, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // 文本协议下工具清单写在系统提示词里，因此请求体不再携带 tools 字段。
        var request = new ChatRequest
        {
            Messages = context.Messages,
            Tools = [],
            Temperature = _options.Temperature,
            MaxTokens = _options.MaxTokens,
            Stream = _options.Stream,
        };

        string content;
        TokenUsage? usage = null;

        // 计时使用单调时钟：系统时间调整不会让耗时出现负值或跳变。
        var stopwatch = Stopwatch.StartNew();
        TimeSpan? timeToFirstToken = null;

        if (_options.Stream)
        {
            // 仍然采用流式：文本增量实时透出给调用方，但协议解析必须等全文到齐。
            // 流式只影响观感，不影响解析的正确性——解析始终基于完整文本。
            var builder = new StringBuilder();
            TokenUsage? lastUsage = null;

            await foreach (var chunk in _model.StreamAsync(request, ct).ConfigureAwait(false))
            {
                // 用量随只含 usage 的尾包到达，该尾包没有文本内容，
                // 必须在跳过空内容之前取走，否则整轮的 token 用量会丢失。
                lastUsage = chunk.Usage ?? lastUsage;

                if (chunk.ContentDelta.Length == 0)
                {
                    continue;
                }

                timeToFirstToken ??= stopwatch.Elapsed;

                builder.Append(chunk.ContentDelta);

                if (context.OnContentDelta is not null)
                {
                    await context.OnContentDelta(chunk.ContentDelta, ct).ConfigureAwait(false);
                }
            }

            usage = lastUsage;
            content = builder.ToString();
        }
        else
        {
            var response = await _model.CompleteAsync(request, ct).ConfigureAwait(false);
            content = response.Content;
            usage = response.Usage;
        }

        var parsed = TextualResponseParser.Parse(content);

        _logger.LogDebug(
            "文本协议推理完成。思考长度 {Thought}，动作数 {Actions}，是否有最终答案 {HasFinal}",
            parsed.Thought?.Length ?? 0,
            parsed.Actions.Count,
            parsed.FinalAnswer is not null);

        if (parsed.FinalAnswer is not null)
        {
            return ReasoningStep.Final(parsed.FinalAnswer, parsed.Thought, usage) with
            {
                Elapsed = stopwatch.Elapsed,
                TimeToFirstToken = timeToFirstToken,
            };
        }

        if (parsed.Actions.Count > 0)
        {
            var toolCalls = parsed.Actions
                .Select(a => new ToolCall
                {
                    Id = $"textual_{Guid.NewGuid():N}"[..17],
                    FunctionName = a.ToolName,
                    ArgumentsJson = a.ArgumentsJson,
                })
                .ToList();

            return ReasoningStep.Action(toolCalls, parsed.Thought, usage) with
            {
                Elapsed = stopwatch.Elapsed,
                TimeToFirstToken = timeToFirstToken,
            };
        }

        // 既没有行动也没有答案：说明模型没有遵守协议格式，交由 Agent 纠正。
        return new ReasoningStep
        {
            Kind = ReasoningStepKind.Unknown,
            Thought = string.IsNullOrWhiteSpace(content) ? null : content,
            Usage = usage,
            Elapsed = stopwatch.Elapsed,
            TimeToFirstToken = timeToFirstToken,
        };
    }
}
