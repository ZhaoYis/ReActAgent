using System.Text.Json;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Eval;

/// <summary>
/// 离线自检用的桩模型：按用例剧本返回工具调用与最终答案。
/// </summary>
/// <remarks>
/// <para><b>用途：</b>让评测骨架在没有网络与真实密钥的情况下也能跑通，
/// 从而把"评测工具本身是否可用"与"模型表现如何"两件事分开。</para>
/// <para><b>行为约定：</b>某条用例声明了 <see cref="EvalCase.ExpectTools"/> 时，
/// 首次调用返回对应的工具调用，收到观测后返回最终答案；
/// 未声明工具的用例直接返回最终答案。</para>
/// <para><b>线程安全：</b>已服务的输入记录在可变集合中，本实现非线程安全，
/// 仅供单线程评测使用。</para>
/// </remarks>
public sealed class StubEvalModel : IChatModel
{
    private readonly IReadOnlyList<EvalCase> _cases;
    private readonly HashSet<string> _servedToolCalls = new(StringComparer.Ordinal);

    /// <summary>
    /// 使用给定用例集合初始化桩模型。
    /// </summary>
    /// <param name="cases">剧本来源；按输入文本匹配。</param>
    /// <exception cref="ArgumentNullException"><paramref name="cases"/> 为 <see langword="null"/> 时抛出。</exception>
    public StubEvalModel(IEnumerable<EvalCase> cases)
    {
        ArgumentNullException.ThrowIfNull(cases);

        _cases = cases.ToArray();
    }

    /// <summary>
    /// 获取已发出的请求数量。
    /// </summary>
    public int RequestCount { get; private set; }

    /// <summary>
    /// 按剧本返回一次响应。
    /// </summary>
    /// <param name="request">模型请求；从中取最后一条用户输入以匹配剧本。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>剧本对应的响应；输入未登记时返回说明文本。</returns>
    public Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        RequestCount++;

        var input = FindLastUserInput(request);
        var evalCase = FindCase(input);

        if (evalCase is null)
        {
            return Task.FromResult(new ChatResponse { Content = $"未登记的输入：{input}" });
        }

        if (evalCase.ExpectTools.Count > 0 && _servedToolCalls.Add(input))
        {
            var calls = evalCase.ExpectTools
                .Select((name, index) => new ToolCall
                {
                    Id = $"call_{index + 1}",
                    FunctionName = name,
                    ArgumentsJson = JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = input })
                })
                .ToArray();

            return Task.FromResult(new ChatResponse { Content = string.Empty, ToolCalls = calls });
        }

        var answer = evalCase.ExpectContains ?? $"已完成：{input}";

        return Task.FromResult(new ChatResponse { Content = answer });
    }

    /// <summary>
    /// 以增量分片的形式返回剧本对应的响应。
    /// </summary>
    /// <param name="request">模型请求；从中取最后一条用户输入以匹配剧本。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>增量片段的异步序列；工具调用同样转成分片下发。</returns>
    public async IAsyncEnumerable<ChatResponseChunk> StreamAsync(
        ChatRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation]
        CancellationToken ct = default)
    {
        var response = await CompleteAsync(request, ct).ConfigureAwait(false);

        yield return new ChatResponseChunk { ContentDelta = response.Content };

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
    }

    /// <summary>
    /// 找出请求中的最后一条用户输入。
    /// </summary>
    /// <param name="request">模型请求。</param>
    /// <returns>最后一条用户消息的内容；没有时返回空字符串。</returns>
    private static string FindLastUserInput(ChatRequest request)
    {
        for (var i = request.Messages.Count - 1; i >= 0; i--)
        {
            if (request.Messages[i].Role == ChatRole.User)
            {
                return request.Messages[i].Content;
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// 按输入文本查找用例。
    /// </summary>
    /// <param name="input">用户输入。</param>
    /// <returns>匹配的用例；没有时返回 <see langword="null"/>。</returns>
    private EvalCase? FindCase(string input)
    {
        return _cases.FirstOrDefault(c => string.Equals(c.Input, input, StringComparison.Ordinal));
    }
}
