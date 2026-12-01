namespace ReActAgent.Abstractions;

using ReActAgent.Abstractions.Models;

/// <summary>
/// 抽象把一段历史对话压缩为摘要文本的能力。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现必须返回可直接回填给模型的纯文本，
/// 且不得丢失"用户是谁、要解决什么、已经得到什么结论"这三类关键事实。</para>
/// <para><b>幂等性：</b>对同一段消息重复调用应产出语义等价的摘要。</para>
/// <para><b>线程安全：</b>实现必须允许并发调用。</para>
/// <para><b>失败语义：</b>实现可以抛出异常；调用方负责降级
/// （例如改为直接丢弃最早的历史），不得让摘要失败中断整个会话。</para>
/// </remarks>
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
