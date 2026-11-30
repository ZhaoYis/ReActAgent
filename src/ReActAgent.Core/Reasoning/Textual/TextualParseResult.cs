namespace ReActAgent.Core.Reasoning.Textual;

/// <summary>
/// 表示一次文本协议解析的结果。
/// </summary>
internal sealed record TextualParseResult
{
    /// <summary>模型的思考文本。</summary>
    public string? Thought { get; init; }

    /// <summary>解析出的工具调用集合。</summary>
    public IReadOnlyList<ParsedAction> Actions { get; init; } = [];

    /// <summary>最终答案文本。</summary>
    public string? FinalAnswer { get; init; }
}
