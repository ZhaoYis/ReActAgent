namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一条对话消息。
/// </summary>
public sealed record ChatMessage
{
    /// <summary>
    /// 获取消息的发送方角色。
    /// </summary>
    public required ChatRole Role { get; init; }

    /// <summary>
    /// 获取消息的文本内容。
    /// </summary>
    /// <remarks>
    /// 当消息仅用于承载工具调用请求时，允许为空字符串。
    /// </remarks>
    public required string Content { get; init; }

    /// <summary>
    /// 获取该消息附带的工具调用请求集合；非助手消息恒为空集合。
    /// </summary>
    public IReadOnlyList<ToolCall> ToolCalls { get; init; } = [];

    /// <summary>
    /// 获取该消息所回应的工具调用标识；仅 <see cref="ChatRole.Tool"/> 角色的消息有值。
    /// </summary>
    /// <remarks>
    /// 该标识必须与 <see cref="ToolCall.Id"/> 严格对应，否则服务端会拒绝关联工具结果。
    /// </remarks>
    public string? ToolCallId { get; init; }

    /// <summary>
    /// 创建一条系统指令消息。
    /// </summary>
    /// <param name="content">系统指令文本。</param>
    /// <returns>角色为 <see cref="ChatRole.System"/> 的消息。</returns>
    public static ChatMessage System(string content)
    {
        return new ChatMessage { Role = ChatRole.System, Content = content };
    }

    /// <summary>
    /// 创建一条用户消息。
    /// </summary>
    /// <param name="content">用户输入文本。</param>
    /// <returns>角色为 <see cref="ChatRole.User"/> 的消息。</returns>
    public static ChatMessage User(string content)
    {
        return new ChatMessage { Role = ChatRole.User, Content = content };
    }

    /// <summary>
    /// 创建一条助手消息。
    /// </summary>
    /// <param name="content">助手回复文本；仅携带工具调用时允许为空字符串。</param>
    /// <param name="toolCalls">助手请求的工具调用集合，可为 <see langword="null"/>。</param>
    /// <returns>角色为 <see cref="ChatRole.Assistant"/> 的消息。</returns>
    public static ChatMessage Assistant(string content, IReadOnlyList<ToolCall>? toolCalls = null)
    {
        return new ChatMessage { Role = ChatRole.Assistant, Content = content, ToolCalls = toolCalls ?? [] };
    }

    /// <summary>
    /// 创建一条工具结果消息。
    /// </summary>
    /// <param name="toolCallId">被回应的工具调用标识，必须与请求侧一致。</param>
    /// <param name="content">工具执行结果文本；执行失败时应填入错误说明。</param>
    /// <returns>角色为 <see cref="ChatRole.Tool"/> 的消息。</returns>
    public static ChatMessage Tool(string toolCallId, string content)
    {
        return new ChatMessage { Role = ChatRole.Tool, Content = content, ToolCallId = toolCallId };
    }
}
