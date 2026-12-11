using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象系统提示词的构建方式。
/// </summary>
public interface IPromptBuilder
{
    /// <summary>
    /// 构建系统提示词。
    /// </summary>
    /// <param name="tools">本次任务可用的工具定义集合。</param>
    /// <returns>系统提示词文本。</returns>
    string BuildSystemPrompt(IReadOnlyList<ToolDefinition> tools);
}
