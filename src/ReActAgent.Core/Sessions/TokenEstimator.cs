using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 估算文本与消息占用的 token 数。
/// </summary>
/// <remarks>
/// <para><b>为什么需要估算：</b>上下文预算必须以 token 为单位才准确。
/// 字符数与 token 数不是线性关系：英文约 4 个字符折 1 个 token，
/// 中文约 1 个汉字折 0.6–1 个 token；按字符设预算在中文场景会高估安全边际 2–3 倍，
/// 长会话仍可能撞上下文上限被服务端拒绝。</para>
/// <para><b>估算口径：</b>启发式，不做真实分词——真实分词依赖厂商词表，
/// 本项目不绑定任何厂商（C# 14 通用库定位，见 AGENTS.md §3）。
/// 估算值只用于"是否接近上限"的判断，不用于计费。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public sealed class TokenEstimator
{
    /// <summary>
    /// 非中日韩字符折算 1 个 token 所需的字符数。
    /// </summary>
    /// <remarks>
    /// 取 4 是英语文本的常见量级（一个 token 约 4 个英文字符）。
    /// 该值偏保守（估算略高于实际），宁可高估也不要让请求超出上下文窗口。
    /// </remarks>
    private const int CharsPerToken = 4;

    /// <summary>
    /// 单条消息的固定开销（角色标签与分隔符）对应的 token 数。
    /// </summary>
    private const int PerMessageOverhead = 4;

    /// <summary>
    /// 获取默认估算器实例。
    /// </summary>
    public static TokenEstimator Default { get; } = new();

    /// <summary>
    /// 估算一段文本占用的 token 数。
    /// </summary>
    /// <param name="text">待估算的文本；为 <see langword="null"/> 或空白时返回 0。</param>
    /// <returns>估算出的 token 数。</returns>
    public int EstimateText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var tokens = 0;
        var latinRun = 0;

        foreach (var ch in text)
        {
            if (IsCjk(ch))
            {
                // 中日韩字符按 1 字 1 token 计；此前累积的拉丁字符单独折算。
                tokens += (latinRun + CharsPerToken - 1) / CharsPerToken;
                latinRun = 0;
                tokens++;
            }
            else
            {
                latinRun++;
            }
        }

        tokens += (latinRun + CharsPerToken - 1) / CharsPerToken;

        return tokens;
    }

    /// <summary>
    /// 估算单条消息占用的 token 数。
    /// </summary>
    /// <param name="message">待估算的消息。</param>
    /// <returns>估算出的 token 数。</returns>
    public int EstimateMessage(ChatMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var tokens = PerMessageOverhead + EstimateText(message.Content);

        foreach (var call in message.ToolCalls)
        {
            tokens += EstimateText(call.FunctionName) + EstimateText(call.ArgumentsJson);
        }

        return tokens;
    }

    /// <summary>
    /// 估算一段消息历史占用的 token 数。
    /// </summary>
    /// <param name="messages">待估算的消息集合。</param>
    /// <returns>估算出的 token 数。</returns>
    public int EstimateMessages(IReadOnlyList<ChatMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var tokens = 0;

        foreach (var message in messages)
        {
            tokens += EstimateMessage(message);
        }

        return tokens;
    }

    /// <summary>
    /// 判断字符是否属于中日韩文字与全角符号。
    /// </summary>
    /// <param name="ch">待判断的字符。</param>
    /// <returns>属于中日韩范围返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 覆盖 CJK 统一表意文字（U+4E00–U+9FFF）、CJK 扩展 A（U+3400–U+4DBF）、
    /// CJK 符号与标点（U+3000–U+303F）、假名与谚文（U+3040–U+D7AF）、
    /// 以及全角形式（U+FF00–U+FFEF）。
    /// </remarks>
    private static bool IsCjk(char ch) =>
        (ch >= '\u4E00' && ch <= '\u9FFF') ||
        (ch >= '\u3400' && ch <= '\u4DBF') ||
        (ch >= '\u3000' && ch <= '\u303F') ||
        (ch >= '\u3040' && ch <= '\uD7AF') ||
        (ch >= '\uFF00' && ch <= '\uFFEF');
}
