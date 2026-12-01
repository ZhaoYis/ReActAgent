using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 按字符预算裁剪发往模型的消息历史。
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
    public static IReadOnlyList<ChatMessage> Trim(IReadOnlyList<ChatMessage> messages, int maxChars)
    {
        ArgumentNullException.ThrowIfNull(messages);

        if (maxChars <= 0 || messages.Count == 0)
        {
            return messages;
        }

        var total = EstimateSize(messages);

        if (total <= maxChars)
        {
            return messages;
        }

        // 系统提示词独占头部，任何情况下都不参与裁剪。
        var headCount = messages[0].Role == ChatRole.System ? 1 : 0;

        var segments = Segment(messages, headCount);
        var removed = new HashSet<int>();

        // 最后一个回合永远保留：它是当前任务的输入。
        for (var i = 0; i < segments.Count - 1 && total > maxChars; i++)
        {
            var segment = segments[i];

            // 不完整的回合不能丢：丢一半会让 tool 消息失去对应的调用请求。
            if (!IsComplete(messages, segment))
            {
                continue;
            }

            foreach (var index in segment)
            {
                removed.Add(index);
                total -= EstimateSize(messages[index]);
            }
        }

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
    /// <param name="headCount">系统提示词占据的头部条数，不参与回合切分。</param>
    /// <returns>回合索引集合；每条 user 消息开启一个新回合，首条 user 消息之前的消息归入第一个回合。</returns>
    private static List<int[]> Segment(IReadOnlyList<ChatMessage> messages, int headCount)
    {
        var segments = new List<int[]>();
        var start = headCount;

        for (var i = headCount; i < messages.Count; i++)
        {
            if (messages[i].Role != ChatRole.User || i == start)
            {
                continue;
            }

            segments.Add([start, i - 1]);
            start = i;
        }

        if (start < messages.Count)
        {
            segments.Add([start, messages.Count - 1]);
        }


        return segments;
    }

    /// <summary>
    /// 判断一个回合内的工具调用是否都有对应的工具结果。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <param name="segment">回合的索引区间（含起止）。</param>
    /// <returns>回合完整返回 <see langword="true"/>。</returns>
    private static bool IsComplete(IReadOnlyList<ChatMessage> messages, int[] segment)
    {
        var answered = new HashSet<string>(StringComparer.Ordinal);

        for (var i = segment[0]; i <= segment[1]; i++)
        {
            if (messages[i].Role == ChatRole.Tool && messages[i].ToolCallId is { } id)
            {
                answered.Add(id);
            }
        }

        for (var i = segment[0]; i <= segment[1]; i++)
        {
            if (messages[i].Role != ChatRole.Assistant)
            {
                continue;
            }

            foreach (var call in messages[i].ToolCalls)
            {
                if (!answered.Contains(call.Id))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
