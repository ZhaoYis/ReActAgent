using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 按字符预算或消息条数裁剪发往模型的消息历史。
/// </summary>
/// <remarks>
/// <para><b>为什么按"回合"裁剪：</b>OpenAI 协议要求每条 tool 消息都有对应的
/// assistant 工具调用请求，单独丢掉其中一半会被服务端拒绝。
/// 因此本实现只丢弃"完整回合"——从一条 user 消息开始、到下一条 user 消息之前的全部消息。</para>
/// <para><b>永不裁剪：</b>系统提示词与最后一个回合（当前这一轮）始终保留：
/// 前者是行为边界，后者是本轮任务的输入。</para>
/// <para><b>无副作用：</b>裁剪返回新的列表，不修改传入的消息集合，
/// 因此会话存储里的完整历史不受影响。</para>
/// </remarks>
public static class ContextTrimmer
{
    /// <summary>
    /// 单条消息的固定开销（角色标签等），用于粗略估算字符占用。
    /// </summary>
    private const int PerMessageOverhead = 8;

    /// <summary>
    /// 按字符预算裁剪消息历史。
    /// </summary>
    /// <param name="messages">完整消息历史，按时间顺序排列。</param>
    /// <param name="maxChars">允许的最大字符数；小于等于零表示不裁剪。</param>
    /// <returns>裁剪后的消息列表；未发生裁剪时返回原列表。</returns>
    public static IReadOnlyList<ChatMessage> Trim(IReadOnlyList<ChatMessage> messages, int maxChars) =>
        TrimBySize(messages, maxChars, EstimateSize);

    /// <summary>
    /// 按 token 预算裁剪消息历史。
    /// </summary>
    /// <param name="messages">完整消息历史，按时间顺序排列。</param>
    /// <param name="maxTokens">允许的最大 token 数；小于等于零表示不裁剪。</param>
    /// <param name="estimator">token 估算器。</param>
    /// <returns>裁剪后的消息列表；未发生裁剪时返回原列表。</returns>
    /// <remarks>
    /// 与按字符裁剪共用"只丢完整回合"的语义，因此两条预算可以叠加使用：
    /// 先按字符裁剪再按 token 裁剪，结果同时满足两个上限。
    /// </remarks>
    public static IReadOnlyList<ChatMessage> TrimByTokens(
        IReadOnlyList<ChatMessage> messages,
        int maxTokens,
        TokenEstimator estimator)
    {
        ArgumentNullException.ThrowIfNull(estimator);

        return TrimBySize(messages, maxTokens, message => estimator.EstimateMessage(message));
    }

    /// <summary>
    /// 按统一的裁剪流程丢弃最早的完整回合，直到占用量落入预算内。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <param name="maxSize">允许的最大占用量；小于等于零表示不裁剪。</param>
    /// <param name="sizeOf">计算单条消息占用量的委托。</param>
    /// <returns>裁剪后的消息列表；未发生裁剪时返回原列表。</returns>
    private static IReadOnlyList<ChatMessage> TrimBySize(
        IReadOnlyList<ChatMessage> messages,
        int maxSize,
        Func<ChatMessage, int> sizeOf)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(sizeOf);

        if (maxSize <= 0 || messages.Count == 0)
        {
            return messages;
        }

        var total = 0;

        foreach (var message in messages)
        {
            total += sizeOf(message);
        }

        if (total <= maxSize)
        {
            return messages;
        }

        var segments = Segment(messages);
        var removed = new HashSet<int>();

        // 最后一个回合永远保留：它是当前任务的输入。
        for (var i = 0; i < segments.Count - 1 && total > maxSize; i++)
        {
            var segment = segments[i];

            // 不完整的回合不能丢：丢一半会让 tool 消息失去对应的调用请求。
            if (!IsComplete(messages, segment))
            {
                continue;
            }

            foreach (var index in Range(segment))
            {
                removed.Add(index);
                total -= sizeOf(messages[index]);
            }
        }

        return Materialize(messages, removed);
    }

    /// <summary>
    /// 按消息条数裁剪消息历史。
    /// </summary>
    /// <param name="messages">完整消息历史，按时间顺序排列。</param>
    /// <param name="maxCount">允许保留的最大消息条数；小于 1 表示不裁剪。</param>
    /// <returns>裁剪后的消息列表；未发生裁剪时返回原列表。</returns>
    /// <remarks>
    /// 与 <see cref="Trim"/> 一样只丢弃完整回合：按条数截断若不考虑回合边界，
    /// 会切出"工具结果找不到对应调用请求"的非法序列。
    /// 实际保留条数可能略多于 <paramref name="maxCount"/>：宁可多留一轮，也不留下半截回合。
    /// </remarks>
    public static IReadOnlyList<ChatMessage> TrimToCount(IReadOnlyList<ChatMessage> messages, int maxCount)
    {
        ArgumentNullException.ThrowIfNull(messages);

        if (maxCount < 1 || messages.Count <= maxCount)
        {
            return messages;
        }

        var segments = Segment(messages);
        var removed = new HashSet<int>();
        var remaining = messages.Count;

        for (var i = 0; i < segments.Count - 1 && remaining > maxCount; i++)
        {
            var segment = segments[i];

            // 不完整的回合不能丢：丢一半会让 tool 消息失去对应的调用请求。
            if (!IsComplete(messages, segment))
            {
                continue;
            }

            foreach (var index in Range(segment))
            {
                if (removed.Add(index))
                {
                    remaining--;
                }
            }
        }

        return Materialize(messages, removed);
    }

    /// <summary>
    /// 找出从指定位置起的下一个回合起点。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <param name="fromIndex">起始查找位置。</param>
    /// <returns>下一条 user 消息的下标；没有则返回 <paramref name="messages"/> 的长度。</returns>
    /// <remarks>
    /// 回合起点必须是 user 消息：以此为界切分才能保证
    /// "工具结果一定有对应的调用请求"。
    /// </remarks>
    public static int NextRoundStart(IReadOnlyList<ChatMessage> messages, int fromIndex)
    {
        ArgumentNullException.ThrowIfNull(messages);

        for (var i = Math.Max(0, fromIndex); i < messages.Count; i++)
        {
            if (messages[i].Role == ChatRole.User)
            {
                return i;
            }
        }

        return messages.Count;
    }

    /// <summary>
    /// 估算一段消息占用的字符数。
    /// </summary>
    /// <param name="messages">待估算的消息集合。</param>
    /// <returns>估算出的字符数。</returns>
    public static int EstimateSize(IReadOnlyList<ChatMessage> messages)
    {
        var total = 0;

        foreach (var message in messages)
        {
            total += EstimateSize(message);
        }

        return total;
    }

    /// <summary>
    /// 估算单条消息占用的字符数。
    /// </summary>
    /// <param name="message">待估算的消息。</param>
    /// <returns>估算出的字符数。</returns>
    private static int EstimateSize(ChatMessage message)
    {
        var size = message.Content.Length + PerMessageOverhead;

        foreach (var call in message.ToolCalls)
        {
            size += call.FunctionName.Length + call.ArgumentsJson.Length;
        }

        return size;
    }

    /// <summary>
    /// 把消息历史切分为回合。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <returns>回合区间集合；每条 user 消息开启一个新回合。</returns>
    /// <remarks>
    /// 系统提示词独占头部，不参与回合切分，因此永远不会被裁剪。
    /// </remarks>
    private static List<Round> Segment(IReadOnlyList<ChatMessage> messages)
    {
        var segments = new List<Round>();

        // 系统提示词独占头部，任何情况下都不参与裁剪。
        var start = messages.Count > 0 && messages[0].Role == ChatRole.System ? 1 : 0;

        for (var i = start; i < messages.Count; i++)
        {
            if (messages[i].Role != ChatRole.User || i == start)
            {
                continue;
            }

            segments.Add(new Round(start, i - 1));
            start = i;
        }

        if (start < messages.Count)
        {
            segments.Add(new Round(start, messages.Count - 1));
        }

        return segments;
    }

    /// <summary>
    /// 判断一个回合内的工具调用是否都有对应的工具结果。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <param name="segment">回合区间（含起止）。</param>
    /// <returns>回合完整返回 <see langword="true"/>。</returns>
    private static bool IsComplete(IReadOnlyList<ChatMessage> messages, Round segment)
    {
        var answered = new HashSet<string>(StringComparer.Ordinal);

        foreach (var index in Range(segment))
        {
            if (messages[index].Role == ChatRole.Tool && messages[index].ToolCallId is { } id)
            {
                answered.Add(id);
            }
        }

        foreach (var index in Range(segment))
        {
            if (messages[index].Role != ChatRole.Assistant)
            {
                continue;
            }

            foreach (var call in messages[index].ToolCalls)
            {
                if (!answered.Contains(call.Id))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// 展开一个回合覆盖的下标。
    /// </summary>
    /// <param name="segment">回合区间。</param>
    /// <returns>该回合覆盖的下标序列。</returns>
    private static IEnumerable<int> Range(Round segment)
    {
        for (var i = segment.Start; i <= segment.End; i++)
        {
            yield return i;
        }
    }

    /// <summary>
    /// 按被移除的下标重建消息列表。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <param name="removed">被移除的下标集合。</param>
    /// <returns>裁剪后的消息列表；没有移除任何消息时返回原列表。</returns>
    private static IReadOnlyList<ChatMessage> Materialize(
        IReadOnlyList<ChatMessage> messages,
        HashSet<int> removed)
    {
        if (removed.Count == 0)
        {
            return messages;
        }

        var result = new List<ChatMessage>(messages.Count - removed.Count);

        for (var i = 0; i < messages.Count; i++)
        {
            if (!removed.Contains(i))
            {
                result.Add(messages[i]);
            }
        }

        return result;
    }

    /// <summary>
    /// 表示一个回合在消息列表中的下标区间（含起止）。
    /// </summary>
    /// <param name="Start">起始下标。</param>
    /// <param name="End">结束下标。</param>
    private readonly record struct Round(int Start, int End);
}
