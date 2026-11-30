using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 聚合流式响应中分散的工具调用分片，还原出完整的工具调用。
/// </summary>
/// <remarks>
/// <para><b>协议约定：</b>流式响应会把一次工具调用拆成多个分片下发，
/// 同一调用的所有分片共享 <see cref="ToolCallDelta.Index"/>：</para>
/// <list type="bullet">
///   <item><description><c>id</c> 与 <c>function.name</c> 通常仅首个分片携带；</description></item>
///   <item><description><c>function.arguments</c> 是增量片段，必须按顺序拼接而非覆盖。</description></item>
/// </list>
/// <para>参数未聚合完整就执行工具，会拿到半截 JSON，导致解析失败或参数错位。</para>
/// </remarks>
public sealed class ToolCallAccumulator
{
    private readonly Dictionary<int, MutableToolCall> _calls = [];

    /// <summary>
    /// 获取当前已聚合的工具调用数量。
    /// </summary>
    public int Count => _calls.Count;

    /// <summary>
    /// 吸收一个工具调用分片。
    /// </summary>
    /// <param name="delta">待吸收的分片。</param>
    /// <exception cref="ArgumentNullException"><paramref name="delta"/> 为 <see langword="null"/> 时抛出。</exception>
    public void Add(ToolCallDelta delta)
    {
        ArgumentNullException.ThrowIfNull(delta);

        if (!_calls.TryGetValue(delta.Index, out var call))
        {
            call = new MutableToolCall();
            _calls[delta.Index] = call;
        }

        // id 与 name 只在首个分片出现，后续分片为 null；此处保留先到的值不被覆盖。
        if (!string.IsNullOrEmpty(delta.Id))
        {
            call.Id = delta.Id;
        }

        if (!string.IsNullOrEmpty(delta.FunctionName))
        {
            call.FunctionName = delta.FunctionName;
        }

        if (!string.IsNullOrEmpty(delta.ArgumentsDelta))
        {
            // 关键：arguments 是增量片段，必须拼接而非覆盖。
            call.ArgumentsJson += delta.ArgumentsDelta;
        }
    }

    /// <summary>
    /// 产出当前已聚合出的完整工具调用集合。
    /// </summary>
    /// <returns>按分片序号升序排列的工具调用集合。</returns>
    /// <remarks>
    /// 参数尚未聚合完整时返回的结果不可用于执行工具——
    /// 调用方应在流结束后再调用本方法。
    /// </remarks>
    public IReadOnlyList<ToolCall> Build()
    {
        var result = new List<ToolCall>(_calls.Count);

        foreach (var index in _calls.Keys.Order())
        {
            var call = _calls[index];
            result.Add(new ToolCall
            {
                // 缺失 id 时用序号兜底，保证工具结果能被正确关联回调用。
                Id = string.IsNullOrEmpty(call.Id) ? $"call_{index}" : call.Id,
                FunctionName = call.FunctionName ?? string.Empty,
                ArgumentsJson = string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson,
            });
        }

        return result;
    }

    private sealed class MutableToolCall
    {
        public string? Id { get; set; }

        public string? FunctionName { get; set; }

        public string ArgumentsJson { get; set; } = string.Empty;
    }
}
