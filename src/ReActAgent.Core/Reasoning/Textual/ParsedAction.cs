namespace ReActAgent.Core.Reasoning.Textual;

/// <summary>
/// 表示从文本中解析出的一次工具调用。
/// </summary>
/// <param name="ToolName">被调用的工具名。</param>
/// <param name="ArgumentsJson">归一化后的参数 JSON 文本。</param>
internal sealed record ParsedAction(string ToolName, string ArgumentsJson);
