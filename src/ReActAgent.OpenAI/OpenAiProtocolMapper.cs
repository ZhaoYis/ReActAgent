using System.Text.Json;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.OpenAI.Dtos;

namespace ReActAgent.OpenAI;

/// <summary>
/// 在领域模型与 OpenAI 协议的 wire 格式之间做双向转换。
/// </summary>
internal static class OpenAiProtocolMapper
{
    /// <summary>
    /// 把领域层的补全请求转换为 OpenAI 协议的请求体。
    /// </summary>
    /// <param name="request">领域层请求。</param>
    /// <param name="model">本次请求使用的模型标识。</param>
    /// <param name="options">用于填充默认采样参数与流式扩展的配置。</param>
    /// <returns>可直接序列化的请求体。</returns>
    public static ChatCompletionRequestDto ToRequest(ChatRequest request, string model, OpenAiOptions options)
    {
        var dto = new ChatCompletionRequestDto
        {
            Model = model,
            Messages = request.Messages.Select(ToMessageDto).ToList(),
            Temperature = request.Temperature ?? options.Temperature,
            MaxTokens = request.MaxTokens ?? options.MaxTokens,
            TopP = request.TopP,
            Stream = request.Stream
        };

        // 工具集合为空时整个 tools 字段必须省略：部分服务端会对空数组直接报错。
        if (request.Tools.Count > 0)
        {
            dto.Tools = request.Tools.Select(ToToolDto).ToList();
        }

        if (!string.IsNullOrWhiteSpace(request.ToolChoice))
        {
            dto.ToolChoice = JsonSerializer.SerializeToElement(request.ToolChoice);
        }

        if (request.StopSequences.Count > 0)
        {
            dto.Stop = request.StopSequences.ToList();
        }

        if (request.Stream && options.IncludeUsageInStream)
        {
            dto.StreamOptions = new StreamOptionsDto { IncludeUsage = true };
        }

        if (request.ResponseFormat is { } responseFormat)
        {
            dto.ResponseFormat = ToResponseFormatDto(responseFormat);
        }

        return dto;
    }

    /// <summary>
    /// 把 OpenAI 协议的非流式响应转换为领域层的补全响应。
    /// </summary>
    /// <param name="dto">协议响应体。</param>
    /// <returns>领域层响应。</returns>
    /// <exception cref="ProtocolException">响应中缺少任何候选结果时抛出。</exception>
    public static ChatResponse ToResponse(ChatCompletionResponseDto dto)
    {
        var choice = dto.Choices.FirstOrDefault()
                     ?? throw new ProtocolException("OpenAI 协议响应中缺少 choices 字段，无法确定模型回复内容。");

        var message = choice.Message
                      ?? throw new ProtocolException("OpenAI 协议响应中缺少 choices[0].message 字段，无法确定模型回复内容。");

        return new ChatResponse
        {
            Content = message.Content ?? string.Empty,
            ToolCalls = message.ToolCalls?.Select(ToToolCall).ToList() ?? [],
            FinishReason = ParseFinishReason(choice.FinishReason),
            Usage = ToTokenUsage(dto.Usage),
            Model = dto.Model,
            ResponseId = dto.Id
        };
    }

    /// <summary>
    /// 把 OpenAI 协议的流式分片转换为领域层的增量片段。
    /// </summary>
    /// <param name="dto">协议流式分片。</param>
    /// <returns>领域层增量片段；该分片不含任何有效内容时返回 <see langword="null"/>。</returns>
    public static ChatResponseChunk? ToChunk(ChatCompletionResponseDto dto)
    {
        var choice = dto.Choices.FirstOrDefault();
        if (choice is null)
        {
            // 仅携带 usage 的尾包没有 choices，属于正常情况。
            return dto.Usage is null ? null : new ChatResponseChunk { Usage = ToTokenUsage(dto.Usage) };
        }

        var delta = choice.Delta;
        var chunk = new ChatResponseChunk
        {
            ContentDelta = delta?.Content ?? string.Empty,
            FinishReason = ParseFinishReason(choice.FinishReason),
            Usage = ToTokenUsage(dto.Usage),
            ToolCallDeltas = delta?.ToolCalls?
                .Select(t => new ToolCallDelta
                {
                    Index = t.Index,
                    Id = t.Id,
                    FunctionName = t.Function?.Name,
                    ArgumentsDelta = t.Function?.Arguments
                })
                .ToList() ?? []
        };

        // 尾包可能只带 finish_reason 与 usage，不带任何文本或工具分片。
        return chunk.ContentDelta.Length == 0 && chunk.ToolCallDeltas.Count == 0 && chunk.FinishReason is null
            ? null
            : chunk;
    }

    /// <summary>
    /// 把协议的停止原因字符串映射为领域枚举。
    /// </summary>
    /// <param name="value">协议中的 <c>finish_reason</c> 原始值。</param>
    /// <returns>对应的枚举值；无法识别时返回 <see cref="FinishReason.Unknown"/>。</returns>
    public static FinishReason? ParseFinishReason(string? value)
    {
        return value switch
        {
            null => null,
            "stop" => FinishReason.Stop,
            "length" => FinishReason.Length,
            "tool_calls" or "function_call" => FinishReason.ToolCalls,
            "content_filter" => FinishReason.ContentFilter,
            _ => FinishReason.Unknown
        };
    }

    private static MessageDto ToMessageDto(ChatMessage message)
    {
        var dto = new MessageDto
        {
            Role = ToRoleString(message.Role),
            ToolCallId = message.ToolCallId
        };

        // 助手消息仅携带工具调用时 content 必须为 null：
        // 部分服务端会拒绝 content 为空字符串的纯工具调用消息。
        if (message.Role == ChatRole.Assistant && message.ToolCalls.Count > 0)
        {
            dto.Content = string.IsNullOrEmpty(message.Content) ? null : message.Content;
            dto.ToolCalls = message.ToolCalls.Select(ToToolCallDto).ToList();
        }
        else
        {
            dto.Content = message.Content;
        }

        return dto;
    }

    private static string ToRoleString(ChatRole role)
    {
        return role switch
        {
            ChatRole.System => "system",
            ChatRole.User => "user",
            ChatRole.Assistant => "assistant",
            ChatRole.Tool => "tool",
            _ => throw new ProtocolException($"未知的消息角色：{role}。")
        };
    }

    private static ResponseFormatDto ToResponseFormatDto(ResponseFormat format)
    {
        var dto = new ResponseFormatDto { Type = format.Type };

        // json_schema 形态由服务端约定为对象：
        // 直接透传调用方给出的 schema 内容，不做结构改写。
        if (format.Type == ResponseFormat.JsonSchemaType && format.JsonSchema is { } schema)
        {
            dto.JsonSchema = new JsonSchemaDto
            {
                Name = "response",
                Schema = schema
            };
        }

        return dto;
    }

    private static ToolDto ToToolDto(ToolDefinition definition)
    {
        return new ToolDto
        {
            Type = definition.Type,
            Function = new FunctionDefinitionDto
            {
                Name = definition.Function.Name,
                Description = definition.Function.Description,
                Parameters = definition.Function.Parameters
            }
        };
    }

    private static ToolCallDto ToToolCallDto(ToolCall call)
    {
        return new ToolCallDto
        {
            Id = call.Id,
            Type = "function",
            Function = new FunctionCallDto
            {
                Name = call.FunctionName,
                Arguments = call.ArgumentsJson
            }
        };
    }

    private static ToolCall ToToolCall(ToolCallDto dto)
    {
        return new ToolCall
        {
            Id = dto.Id,
            FunctionName = dto.Function.Name,
            // 部分服务端在无参数时返回空字符串；归一化为空对象，避免下游 JSON 解析失败。
            ArgumentsJson = string.IsNullOrWhiteSpace(dto.Function.Arguments) ? "{}" : dto.Function.Arguments
        };
    }

    private static TokenUsage? ToTokenUsage(UsageDto? usage)
    {
        return usage is null
            ? null
            : new TokenUsage
            {
                PromptTokens = usage.PromptTokens,
                CompletionTokens = usage.CompletionTokens,
                TotalTokens = usage.TotalTokens,
                // 明细字段是可选的：部分服务商不返回，缺失时按 0 处理。
                CacheReadTokens = usage.PromptTokensDetails?.CachedTokens ?? 0,
                CacheWriteTokens = 0,
                ReasoningTokens = usage.CompletionTokensDetails?.ReasoningTokens ?? 0
            };
    }
}
