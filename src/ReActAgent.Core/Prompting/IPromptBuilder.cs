using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Prompting;

/// <summary>
/// 抽象系统提示词的构建方式。
/// </summary>
/// <remarks>
/// <b>契约：</b>实现必须返回非空文本；返回的提示词会被作为消息历史的第一条系统消息注入。
/// </remarks>
public interface IPromptBuilder
{
    /// <summary>
    /// 构建系统提示词。
    /// </summary>
    /// <param name="tools">本次任务可用的工具定义集合。</param>
    /// <returns>系统提示词文本。</returns>
    string BuildSystemPrompt(IReadOnlyList<ToolDefinition> tools);
}
