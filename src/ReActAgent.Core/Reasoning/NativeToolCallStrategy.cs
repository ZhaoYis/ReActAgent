using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 基于原生 function calling 的推理策略。
/// </summary>
/// <remarks>
/// <para><b>提示词格式：</b>不依赖任何私有格式，工具清单通过协议的 <c>tools</c> 字段传递。</para>
/// <para><b>适用模型能力：</b>要求模型支持 function calling；
/// 不支持时应改用 <see cref="TextualReasoningStrategy"/>。</para>
/// <para><b>解析失败的降级：</b>本策略不存在文本解析环节，
/// 因此没有解析失败的可能；服务端返回协议异常时以异常形式上抛，由 Agent 统一重试。</para>
/// </remarks>
public sealed class NativeToolCallStrategy : IReasoningStrategy
{
    private readonly IChatModel _model;
    private readonly AgentOptions _options;
    private readonly ILogger<NativeToolCallStrategy> _logger;

    /// <summary>
    /// 使用给定的模型客户端与运行参数初始化策略。
    /// </summary>
    /// <param name="model">模型客户端。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public NativeToolCallStrategy(IChatModel model, AgentOptions options, ILogger<NativeToolCallStrategy>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(options);

        _model = model;
        _options = options;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<NativeToolCallStrategy>.Instance;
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

        var request = new ChatRequest
        {
            Messages = InstructionMerger.Merge(context.Messages, context.Instruction),
            Tools = context.Tools,
            Temperature = _options.Temperature,
            MaxTokens = _options.MaxTokens,
            Stream = _options.Stream,
            ResponseFormat = BuildResponseFormat(),
        };

        // 计时使用单调时钟：系统时间调整不会让耗时出现负值或跳变。
        var stopwatch = Stopwatch.StartNew();

        if (!_options.Stream)
        {
            var response = await _model.CompleteAsync(request, ct).ConfigureAwait(false);

            // 非流式调用无法测得首字延迟：整体耗时包含生成，无法拆出等待首字的时长。
            return Build(response.Content, response.ToolCalls, response.Usage) with
            {
                Elapsed = stopwatch.Elapsed,
                ModelName = response.Model,
                ResponseId = response.ResponseId,
            };
        }

        var content = new StringBuilder();
        var accumulator = new ToolCallAccumulator();
        TokenUsage? usage = null;
        TimeSpan? timeToFirstToken = null;

        await foreach (var chunk in _model.StreamAsync(request, ct).ConfigureAwait(false))
        {
            // 首个有内容的分片即视为首字：工具调用分片同样是模型产出的开始信号。
            if (timeToFirstToken is null && (chunk.ContentDelta.Length > 0 || chunk.ToolCallDeltas.Count > 0))
            {
                timeToFirstToken = stopwatch.Elapsed;
            }

            if (chunk.ContentDelta.Length > 0)
            {
                content.Append(chunk.ContentDelta);

                if (context.OnContentDelta is not null)
                {
                    await context.OnContentDelta(chunk.ContentDelta, ct).ConfigureAwait(false);
                }
            }

            foreach (var delta in chunk.ToolCallDeltas)
            {
                accumulator.Add(delta);
            }

            // 流式协议把用量放在最后一个分片，这里持续覆盖直到拿到为止：
            // 部分服务商会分多次上报用量，只有最后一份才是完整值。
            usage = chunk.Usage ?? usage;
        }

        var toolCalls = accumulator.Build();

        _logger.LogDebug("原生工具调用推理完成。工具调用数 {ToolCalls}", toolCalls.Count);

        return Build(content.ToString(), toolCalls, usage) with
        {
            Elapsed = stopwatch.Elapsed,
            TimeToFirstToken = timeToFirstToken,
        };
    }

    /// <summary>
    /// 按配置构造结构化输出约束。
    /// </summary>
    /// <returns>格式约束；未配置或配置无效时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// schema 文本解析失败时只放弃该约束、不让整轮请求失败：
    /// 结构化输出是增强项，不值得因此中断一次正常推理。
    /// </remarks>
    private ResponseFormat? BuildResponseFormat()
    {
        if (string.IsNullOrWhiteSpace(_options.ResponseFormatType))
        {
            return null;
        }

        var type = _options.ResponseFormatType.Trim();

        if (type == ResponseFormat.JsonObjectType)
        {
            return ResponseFormat.JsonObject();
        }

        if (type != ResponseFormat.JsonSchemaType)
        {
            _logger.LogWarning("未知的结构化输出格式类型 {Type}，本次请求不施加格式约束。", type);
            return null;
        }

        if (string.IsNullOrWhiteSpace(_options.ResponseFormatSchema))
        {
            _logger.LogWarning("结构化输出类型为 {Type} 但未提供 JSON Schema，本次请求不施加格式约束。", type);
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(_options.ResponseFormatSchema);
            return ResponseFormat.WithJsonSchema(document.RootElement.Clone());
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "结构化输出的 JSON Schema 无法解析，本次请求不施加格式约束。");
            return null;
        }
    }

    private static ReasoningStep Build(string content, IReadOnlyList<ToolCall> toolCalls, TokenUsage? usage) =>
        toolCalls.Count > 0
            ? ReasoningStep.Action(toolCalls, usage: usage)
            : string.IsNullOrWhiteSpace(content)
                // 既没有工具调用也没有任何文本：模型没有产出可执行的东西。
                // 按协议解析失败处理，交由 Agent 回填格式纠正提示，
                // 而不是把空字符串当成最终答案静默收敛。
                ? ReasoningStep.Unknown(usage: usage)
                : ReasoningStep.Final(content, usage: usage);
}
