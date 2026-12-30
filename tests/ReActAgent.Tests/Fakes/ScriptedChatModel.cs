using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tests.Fakes;

/// <summary>
/// 脚本化的模型客户端：按预设顺序返回响应、增量分片或异常。
/// </summary>
/// <remarks>
/// 单元测试必须零网络依赖，因此用本替身替代真实模型服务。
/// 每个"轮次"可以是完整响应、增量分片序列或一个异常。
/// </remarks>
public sealed class ScriptedChatModel : IChatModel
{
    private readonly Queue<object> _turns = new();

    /// <summary>
    /// 获取已发出的请求，便于断言消息历史与工具定义。
    /// </summary>
    public List<ChatRequest> Requests { get; } = [];

    /// <summary>
    /// 获取剩余未消费的轮次数量。
    /// </summary>
    public int RemainingTurns => _turns.Count;

    /// <summary>
    /// 排入一个完整响应。
    /// </summary>
    public ScriptedChatModel Enqueue(ChatResponse response)
    {
        _turns.Enqueue(response);
        return this;
    }

    /// <summary>
    /// 排入一个纯文本响应。
    /// </summary>
    public ScriptedChatModel EnqueueText(string content)
    {
        return Enqueue(new ChatResponse { Content = content });
    }

    /// <summary>
    /// 排入一个请求调用工具的响应。
    /// </summary>
    public ScriptedChatModel EnqueueToolCall(string toolName, string argumentsJson, string id = "call_1")
    {
        return Enqueue(new ChatResponse
        {
            Content = string.Empty,
            ToolCalls =
            [
                new ToolCall { Id = id, FunctionName = toolName, ArgumentsJson = argumentsJson }
            ]
        });
    }

    /// <summary>
    /// 排入一组增量分片。
    /// </summary>
    public ScriptedChatModel EnqueueChunks(params ChatResponseChunk[] chunks)
    {
        _turns.Enqueue(chunks);
        return this;
    }

    /// <summary>
    /// 排入一次失败。
    /// </summary>
    public ScriptedChatModel EnqueueException(Exception exception)
    {
        _turns.Enqueue(exception);
        return this;
    }

    /// <summary>
    /// 返回一个完整的响应。
    /// </summary>
    public Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default)
    {
        Requests.Add(request);

        var turn = Dequeue();

        return turn switch
        {
            ChatResponse response => Task.FromResult(response),
            ChatResponseChunk[] chunks => Task.FromResult(Aggregate(chunks)),
            Exception exception => Task.FromException<ChatResponse>(exception),
            _ => throw new InvalidOperationException($"不支持的脚本轮次类型：{turn.GetType().Name}。")
        };
    }

    /// <summary>
    /// 按增量分片返回结果。
    /// </summary>
    public async IAsyncEnumerable<ChatResponseChunk> StreamAsync(
        ChatRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation]
        CancellationToken ct = default)
    {
        Requests.Add(request);

        var turn = Dequeue();

        switch (turn)
        {
            case ChatResponseChunk[] chunks:
                foreach (var chunk in chunks)
                {
                    ct.ThrowIfCancellationRequested();
                    yield return chunk;
                }

                break;

            case ChatResponse response:
                yield return new ChatResponseChunk { ContentDelta = response.Content };

                // 工具调用必须同样转成增量分片：否则流式模式下的替身会静默丢掉工具调用，
                // 行为级用例会在“工具根本没被调用”这种假象上失败。
                for (var index = 0; index < response.ToolCalls.Count; index++)
                {
                    var call = response.ToolCalls[index];

                    yield return new ChatResponseChunk
                    {
                        ToolCallDeltas =
                        [
                            new ToolCallDelta
                            {
                                Index = index,
                                Id = call.Id,
                                FunctionName = call.FunctionName,
                                ArgumentsDelta = call.ArgumentsJson
                            }
                        ]
                    };
                }

                break;

            case Exception exception:
                throw exception;

            default:
                throw new InvalidOperationException($"不支持的脚本轮次类型：{turn.GetType().Name}。");
        }
    }

    private object Dequeue()
    {
        if (_turns.Count == 0)
        {
            throw new InvalidOperationException("脚本化模型没有可用的轮次：测试用例的脚本数量少于实际调用次数。");
        }

        return _turns.Dequeue();
    }

    /// <summary>
    /// 把增量分片合并为完整响应，用于校验非流式路径的聚合结果。
    /// </summary>
    private static ChatResponse Aggregate(ChatResponseChunk[] chunks)
    {
        var content = string.Concat(chunks.Select(c => c.ContentDelta));
        var calls = new Dictionary<int, StringBuilder>();

        foreach (var chunk in chunks)
        {
            foreach (var delta in chunk.ToolCallDeltas)
            {
                if (!calls.TryGetValue(delta.Index, out var builder))
                {
                    builder = new StringBuilder();
                    calls[delta.Index] = builder;
                }

                builder.Append(delta.ArgumentsDelta);
            }
        }

        var toolCalls = calls
            .OrderBy(kvp => kvp.Key)
            .Select(kvp => new ToolCall
            {
                Id = $"call_{kvp.Key}",
                FunctionName = "echo",
                ArgumentsJson = kvp.Value.ToString()
            })
            .ToList();

        return new ChatResponse { Content = content, ToolCalls = toolCalls };
    }
}
