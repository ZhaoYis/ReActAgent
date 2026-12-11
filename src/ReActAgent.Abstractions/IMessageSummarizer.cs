namespace ReActAgent.Abstractions;

using ReActAgent.Abstractions.Models;

/// <summary>
/// 抽象把一段历史对话压缩为摘要文本的能力。
/// </summary>
public interface IMessageSummarizer
{
    /// <summary>
    /// 把指定的消息片段压缩为一段摘要文本。
    /// </summary>
    /// <param name="messages">待压缩的消息片段，按时间顺序排列。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的摘要生成。</param>
    /// <returns>摘要文本；调用方会把它作为一条普通消息回填给模型。</returns>
    Task<string> SummarizeAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default);
}
