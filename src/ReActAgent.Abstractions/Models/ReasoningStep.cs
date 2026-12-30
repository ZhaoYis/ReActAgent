namespace ReActAgent.Abstractions.Models;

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
    /// 获取本次模型调用自身的耗时；未记录时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 该值覆盖请求发出到响应到齐的全过程，包含服务端排队与网络往返。
    /// </remarks>
    public TimeSpan? Elapsed { get; init; }

    /// <summary>
    /// 获取本次模型调用的首字延迟；非流式调用或没有任何增量时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 首字延迟从请求发出计到首个增量到达，是区分"服务端慢"与"模型思考久"的关键指标。
    /// 测不到时留空。
    /// </remarks>
    public TimeSpan? TimeToFirstToken { get; init; }

    /// <summary>
    /// 获取实际完成本次调用的模型标识；服务端未返回时为 <see langword="null"/>。
    /// </summary>
    public string? ModelName { get; init; }

    /// <summary>
    /// 获取服务端分配的响应标识；服务端未返回时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 该标识用于与服务端日志对账，是排查"请求到底发没发出去"的唯一凭据。
    /// </remarks>
    public string? ResponseId { get; init; }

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
        TokenUsage? usage = null)
    {
        return new ReasoningStep { Kind = ReasoningStepKind.Action, ToolCalls = toolCalls, Thought = thought, Usage = usage };
    }

    /// <summary>
    /// 创建一个“未能解析出行动或答案”的产出。
    /// </summary>
    /// <param name="thought">可选的思考文本。</param>
    /// <param name="usage">可选的 token 用量。</param>
    /// <returns>未知类型的推理产出。</returns>
    /// <remarks>
    /// 该产出不是正常终态：Agent 会回填一条格式纠正提示后继续下一轮，
    /// 让模型有机会按协议重新输出。
    /// </remarks>
    public static ReasoningStep Unknown(string? thought = null, TokenUsage? usage = null)
    {
        return new ReasoningStep { Kind = ReasoningStepKind.Unknown, Thought = thought, Usage = usage };
    }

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
        TokenUsage? usage = null)
    {
        return new ReasoningStep { Kind = ReasoningStepKind.FinalAnswer, FinalAnswer = finalAnswer, Thought = thought, Usage = usage };
    }
}
