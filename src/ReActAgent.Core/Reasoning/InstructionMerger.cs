using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 把附加指令并入系统提示词的工具方法。
/// </summary>
/// <remarks>
/// <para><b>为什么并入系统提示词而不是插入一条用户消息：</b>
/// 历史里 assistant 的工具调用请求后面必须紧跟对应的工具结果消息。
/// 中间插入任何消息都会破坏这层配对，服务端会直接报错。</para>
/// <para><b>副作用：</b>无；只生成新的消息列表，不修改传入的集合。</para>
/// </remarks>
internal static class InstructionMerger
{
    /// <summary>
    /// 把指令并入系统提示词。
    /// </summary>
    /// <param name="messages">完整消息历史。</param>
    /// <param name="instruction">附加指令；为空时原样返回。</param>
    /// <returns>并入指令后的消息列表。</returns>
    public static IReadOnlyList<ChatMessage> Merge(
        IReadOnlyList<ChatMessage> messages,
        string? instruction)
    {
        ArgumentNullException.ThrowIfNull(messages);

        if (string.IsNullOrWhiteSpace(instruction))
        {
            return messages;
        }

        if (messages.Count > 0 && messages[0].Role == ChatRole.System)
        {
            var system = messages[0];
            var merged = new List<ChatMessage>(messages.Count)
            {
                system with { Content = $"{system.Content}\n\n{instruction}" },
            };

            merged.AddRange(messages.Skip(1));

            return merged;
        }

        // 没有系统消息时新建一条：指令必须落在最前面，否则模型会把它当成用户输入。
        var result = new List<ChatMessage>(messages.Count + 1)
        {
            ChatMessage.System(instruction),
        };

        result.AddRange(messages);

        return result;
    }
}
