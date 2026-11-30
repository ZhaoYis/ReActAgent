namespace ReActAgent.Core.Reasoning.Textual;

/// <summary>
/// 表示文本 ReAct 协议中的一个协议段落。
/// </summary>
/// <param name="Keyword">该段落对应的协议关键字。</param>
/// <param name="Value">关键字同一行上冒号之后的文本。</param>
/// <param name="Continuation">关键字之后、直到下一个关键字之前的续行文本。</param>
internal sealed record TextualSegment(
    TextualKeyword Keyword,
    string Value,
    IReadOnlyList<string> Continuation);
