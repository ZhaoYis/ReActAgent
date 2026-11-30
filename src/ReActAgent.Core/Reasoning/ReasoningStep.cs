using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 表示一次推理的产出。
/// </summary>
public sealed record ReasoningStep
{
    /// <summary>
    /// 获取该产出的类型。
    /// </summary>
    public required ReasoningStepKind Kind { get; init; }

    /// <summary>
    /// 获取模型的思考文本；模型未产出可见思考时为 <see langword="null"/>。
    /// </summary>
    public string? Thought { get; init; }

    /// <summary>
    /// 获取请求执行的工具调用集合；仅行动类型有值。
    /// </summary>
    public IReadOnlyList<ToolCall> ToolCalls { get; init; } = [];

    /// <summary>
    /// 获取最终答案文本；仅最终答案类型有值。
    /// </summary>
    public string? FinalAnswer { get; init; }

    /// <summary>
    /// 获取本次模型调用的 token 消耗量；服务端未返回时为 <see langword="null"/>。
    /// </summary>
    public TokenUsage? Usage { get; init; }

    /// <summary>
    /// 创建一次工具调用行动。
    /// </summary>
    /// <param name="toolCalls">请求执行的工具调用集合。</param>
    /// <param name="thought">可选的思考文本。</param>
    /// <param name="usage">可选的 token 用量。</param>
    /// <returns>行动类型的推理产出。</returns>
    public static ReasoningStep Action(
        IReadOnlyList<ToolCall> toolCalls,
        string? thought = null,
        TokenUsage? usage = null) =>
        new() { Kind = ReasoningStepKind.Action, ToolCalls = toolCalls, Thought = thought, Usage = usage };

    /// <summary>
    /// 创建一个最终答案。
    /// </summary>
    /// <param name="finalAnswer">最终答案文本。</param>
    /// <param name="thought">可选的思考文本。</param>
    /// <param name="usage">可选的 token 用量。</param>
    /// <returns>最终答案类型的推理产出。</returns>
    public static ReasoningStep Final(
        string finalAnswer,
        string? thought = null,
        TokenUsage? usage = null) =>
        new() { Kind = ReasoningStepKind.FinalAnswer, FinalAnswer = finalAnswer, Thought = thought, Usage = usage };
}
