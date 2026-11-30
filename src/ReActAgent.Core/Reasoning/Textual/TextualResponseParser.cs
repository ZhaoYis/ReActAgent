namespace ReActAgent.Core.Reasoning.Textual;

/// <summary>
/// 把模型回复的原始文本解析为结构化的推理产出。
/// </summary>
internal static class TextualResponseParser
{
    /// <summary>
    /// 解析模型回复。
    /// </summary>
    /// <param name="text">模型回复的原始文本。</param>
    /// <returns>解析结果；文本为空或不含任何协议关键字时各字段均为空。</returns>
    public static TextualParseResult Parse(string text)
    {
        var segments = TextualScanner.Scan(text);

        return new TextualParseResult
        {
            Thought = ThoughtParser.Parse(segments),
            Actions = ActionParser.Parse(segments),
            FinalAnswer = FinalAnswerParser.Parse(segments),
        };
    }
}
