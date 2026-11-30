using System.Text.RegularExpressions;

namespace ReActAgent.Core.Reasoning.Textual;

/// <summary>
/// 把模型回复的原始文本切分为协议段落。
/// </summary>
/// <remarks>
/// 解析必须容忍模型的脏输出：关键字大小写不一、行首空白、值换行续写、
/// JSON 被代码块包裹。因此本扫描器只识别"行首关键字"，
/// 其余内容一律作为续行保留，交由具体解析器决定如何处理。
/// </remarks>
internal static partial class TextualScanner
{
    /// <summary>
    /// 匹配行首协议关键字。
    /// </summary>
    /// <remarks>
    /// 备选顺序中 <c>Action Input</c> 必须排在 <c>Action</c> 之前，
    /// 否则多词关键字会被前缀先匹配掉。
    /// </remarks>
    [GeneratedRegex(
        @"^\s*(?<kw>Thought|Action\s+Input|Action|Observation|Final\s+Answer)\s*:\s*(?<val>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeywordRegex();

    /// <summary>
    /// 把原始文本切分为协议段落序列。
    /// </summary>
    /// <param name="text">模型回复的原始文本。</param>
    /// <returns>按出现顺序排列的协议段落。</returns>
    public static IReadOnlyList<TextualSegment> Scan(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var segments = new List<TextualSegment>();
        var lines = text.Replace("\r\n", "\n").Split('\n');

        TextualKeyword? current = null;
        var value = string.Empty;
        var continuation = new List<string>();

        foreach (var line in lines)
        {
            var match = KeywordRegex().Match(line);
            if (match.Success)
            {
                Flush(current, value, continuation, segments);

                current = ParseKeyword(match.Groups["kw"].Value);
                value = match.Groups["val"].Value.Trim();
                continuation = [];
            }
            else if (current is not null)
            {
                // 关键字之前的自由文本视为噪声丢弃；之后的非关键字行归入续行。
                continuation.Add(line);
            }
        }

        Flush(current, value, continuation, segments);

        return segments;
    }

    private static void Flush(
        TextualKeyword? keyword,
        string value,
        List<string> continuation,
        List<TextualSegment> segments)
    {
        if (keyword is null)
        {
            return;
        }

        segments.Add(new TextualSegment(keyword.Value, value, continuation));
    }

    private static TextualKeyword ParseKeyword(string raw) => raw.Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant() switch
    {
        "thought" => TextualKeyword.Thought,
        "action" => TextualKeyword.Action,
        "actioninput" => TextualKeyword.ActionInput,
        "observation" => TextualKeyword.Observation,
        "finalanswer" => TextualKeyword.FinalAnswer,
        _ => TextualKeyword.None,
    };
}
