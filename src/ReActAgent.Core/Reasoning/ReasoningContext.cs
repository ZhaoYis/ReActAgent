using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 描述一次推理请求的上下文。
/// </summary>
public sealed record ReasoningContext
{
    /// <summary>
    /// 获取当前的消息历史，按时间顺序排列。
    /// </summary>
    public required IReadOnlyList<ChatMessage> Messages { get; init; }

    /// <summary>
    /// 获取可供模型调用的工具定义集合。
    /// </summary>
    public IReadOnlyList<ToolDefinition> Tools { get; init; } = [];

    /// <summary>
    /// 获取本轮附加给模型的指令。
    /// </summary>
    /// <remarks>
    /// <para>策略装饰器用它把"先计划""继续下一步"这类要求传达给模型，
    /// 而不必改动对话历史——历史里的消息序列不能被插入内容打断，
    /// 那会破坏工具调用与工具结果的配对。</para>
    /// <para>实现应把它并入系统提示词，而不是作为新的用户消息插入历史。</para>
    /// </remarks>
    public string? Instruction { get; init; }

    /// <summary>
    /// 获取内容增量回调；流式模式下模型每产出一段文本即调用一次。
    /// </summary>
    /// <remarks>
    /// 该回调用于把模型的思考过程实时透出给调用方（如命令行渲染器），
    /// 不参与 Agent 的决策逻辑，实现方需自行保证线程安全与幂等。
    /// </remarks>
    public Func<string, CancellationToken, Task>? OnContentDelta { get; init; }
}
