namespace ReActAgent.Core.Reasoning.Textual;

/// <summary>
/// 从协议段落中提取最终答案。
/// </summary>
internal static class FinalAnswerParser
{
    /// <summary>
    /// 提取最后一次出现的最终答案。
    /// </summary>
    /// <param name="segments">协议段落序列。</param>
    /// <returns>最终答案文本；未出现该关键字时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 取最后一次：模型可能先给出草稿答案再修正，取最后一次更接近其最终结论。
    /// </remarks>
    public static string? Parse(IReadOnlyList<TextualSegment> segments)
    {
        for (var i = segments.Count - 1; i >= 0; i--)
        {
            if (segments[i].Keyword != TextualKeyword.FinalAnswer)
            {
                continue;
            }

            var text = ThoughtParser.Join(segments[i]);
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        return null;
    }
}
