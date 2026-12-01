using System.Text.Json;

namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述一次向模型发起的对话补全请求。
/// </summary>
public sealed record ChatRequest
{
    /// <summary>
    /// 获取本次请求携带的消息历史，按时间顺序排列。
    /// </summary>
    public required IReadOnlyList<ChatMessage> Messages { get; init; }

    /// <summary>
    /// 获取本次请求向模型暴露的工具定义集合。
    /// </summary>
    /// <remarks>
    /// 为空集合时不应发送 <c>tools</c> 字段，避免服务端因空数组报错。
    /// </remarks>
    public IReadOnlyList<ToolDefinition> Tools { get; init; } = [];

    /// <summary>
    /// 获取工具选择策略；<see langword="null"/> 表示交由服务端默认行为决定。
    /// </summary>
    /// <remarks>
    /// 常见取值为 <c>auto</c>、<c>none</c>、<c>required</c>，或形如
    /// <c>{"type":"function","function":{"name":"xxx"}}</c> 的对象序列化结果。
    /// </remarks>
    public string? ToolChoice { get; init; }

    /// <summary>
    /// 获取采样温度，取值范围通常为 0 到 2；<see langword="null"/> 表示使用服务端默认值。
    /// </summary>
    public double? Temperature { get; init; }

    /// <summary>
    /// 获取单次回复的最大 token 数；<see langword="null"/> 表示不限制。
    /// </summary>
    public int? MaxTokens { get; init; }

    /// <summary>
    /// 获取核采样阈值；<see langword="null"/> 表示使用服务端默认值。
    /// </summary>
    public double? TopP { get; init; }

    /// <summary>
    /// 获取生成终止的停止序列集合。
    /// </summary>
    public IReadOnlyList<string> StopSequences { get; init; } = [];

    /// <summary>
    /// 获取对模型回复格式的结构化约束；为 <see langword="null"/> 时不施加约束。
    /// </summary>
    /// <remarks>
    /// 只在原生 function calling 模式下有意义：
    /// 文本模式由本地解析器从自然语言里提取行动与答案，不消费该约束。
    /// </remarks>
    public ResponseFormat? ResponseFormat { get; init; }

    /// <summary>
    /// 获取是否要求服务端以 SSE 方式流式返回。
    /// </summary>
    /// <remarks>
    /// 该开关只影响传输方式，不改变请求语义；流式场景下工具参数需要跨分片聚合。
    /// </remarks>
    public bool Stream { get; init; }

    /// <summary>
    /// 获取需要透传给服务端的厂商扩展字段。
    /// </summary>
    /// <remarks>
    /// 用于承载标准协议未定义、但特定厂商支持的参数（例如思维链回传开关），
    /// 以免为单一厂商的私有字段污染领域模型。
    /// </remarks>
    public IReadOnlyDictionary<string, JsonElement> ExtraBody { get; init; } =
        new Dictionary<string, JsonElement>();
}
