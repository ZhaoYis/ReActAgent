namespace ReActAgent.Core.Reasoning.Textual;

/// <summary>
/// 从协议段落中提取模型的思考文本。
/// </summary>
internal static class ThoughtParser
{
    /// <summary>
    /// 提取最后一次出现的思考文本。
    /// </summary>
    /// <param name="segments">协议段落序列。</param>
    /// <returns>思考文本；模型未产出思考时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 取最后一次而非第一次：模型可能先思考再修正，
    /// 与其行动直接相关的往往是最后一次思考。
    /// </remarks>
    public static string? Parse(IReadOnlyList<TextualSegment> segments)
    {
        for (var i = segments.Count - 1; i >= 0; i--)
        {
            if (segments[i].Keyword != TextualKeyword.Thought)
            {
                continue;
            }

            var text = Join(segments[i]);
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        return null;
    }

    internal static string Join(TextualSegment segment)
    {
        if (segment.Continuation.Count == 0)
        {
            return segment.Value;
        }

        var parts = new List<string>(segment.Continuation.Count + 1);
        if (!string.IsNullOrEmpty(segment.Value))
        {
            parts.Add(segment.Value);
        }

        parts.AddRange(segment.Continuation);

        return string.Join('\n', parts).Trim();
    }
}
