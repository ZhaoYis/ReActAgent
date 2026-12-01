using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 基于对话模型的摘要实现。
/// </summary>
/// <remarks>
/// <para><b>依赖：</b>需要一个可用的 <see cref="IChatModel"/>；
/// 本实现只做一次普通的对话补全，不依赖任何厂商特有的摘要接口。</para>
/// <para><b>失败语义：</b>模型不可用时抛出异常，由调用方降级
/// （改为直接丢弃最早的历史），不让摘要失败拖垮会话。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public sealed class ModelMessageSummarizer : IMessageSummarizer
{
    /// <summary>
    /// 摘要文本的最大字符数。
    /// </summary>
    /// <remarks>
    /// 摘要本身也要占用上下文窗口：过长的摘要会抵消压缩带来的收益。
    /// </remarks>
    public const int DefaultMaxSummaryChars = 2000;

    private readonly IChatModel _model;
    private readonly int _maxSummaryChars;

    /// <summary>
    /// 使用给定的模型客户端初始化摘要器。
    /// </summary>
    /// <param name="model">模型客户端。</param>
    /// <param name="maxSummaryChars">摘要文本的最大字符数；小于 1 时使用默认值。</param>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> 为 <see langword="null"/> 时抛出。</exception>
    public ModelMessageSummarizer(IChatModel model, int maxSummaryChars = DefaultMaxSummaryChars)
    {
        ArgumentNullException.ThrowIfNull(model);

        _model = model;
        _maxSummaryChars = maxSummaryChars > 0 ? maxSummaryChars : DefaultMaxSummaryChars;
    }

    /// <summary>
    /// 把指定的消息片段压缩为一段摘要文本。
    /// </summary>
    /// <param name="messages">待压缩的消息片段，按时间顺序排列。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的摘要生成。</param>
    /// <returns>摘要文本。</returns>
    /// <exception cref="Abstractions.Exceptions.ModelInvocationException">模型调用失败时抛出。</exception>
    public async Task<string> SummarizeAsync(
        IReadOnlyList<ChatMessage> messages,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(messages);

        if (messages.Count == 0)
        {
            return string.Empty;
        }

        var request = new ChatRequest
        {
            Messages =
            [
                ChatMessage.System(
                    "你负责把一段多轮对话压缩成简明摘要，供后续对话继续使用。"
                    + "必须保留：用户的身份与目标、已经确定的关键事实与结论、"
                    + "仍然未解决的问题、以及已经做出的不可逆操作。"
                    + "不要保留寒暄与重复内容，直接输出摘要正文。"),
                ChatMessage.User(BuildTranscript(messages)),
            ],
            Stream = false,
            Temperature = 0.2,
        };

        var response = await _model.CompleteAsync(request, ct).ConfigureAwait(false);
        var summary = response.Content.Trim();

        if (summary.Length > _maxSummaryChars)
        {
            summary = summary[.._maxSummaryChars];
        }

        return summary;
    }

    /// <summary>
    /// 把消息片段渲染成可供摘要的对话文本。
    /// </summary>
    /// <param name="messages">待渲染的消息片段。</param>
    /// <returns>对话文本。</returns>
    private static string BuildTranscript(IReadOnlyList<ChatMessage> messages)
    {
        var builder = new StringBuilder();

        foreach (var message in messages)
        {
            builder.Append('[').Append(message.Role).Append("] ");

            if (!string.IsNullOrEmpty(message.Content))
            {
                builder.Append(message.Content);
            }

            foreach (var call in message.ToolCalls)
            {
                builder.Append(" [调用工具 ").Append(call.FunctionName).Append(' ').Append(call.ArgumentsJson).Append(']');
            }

            builder.Append('\n');
        }

        return builder.ToString();
    }
}
