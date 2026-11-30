namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 指定 ReAct 循环采用哪种推理模式。
/// </summary>
public enum ReActMode
{
    /// <summary>
    /// 使用原生 function calling：工具以结构化字段发给模型，模型返回结构化调用请求。
    /// </summary>
    /// <remarks>
    /// 这是推荐模式：参数无需解析、工具可并行调用、错误率最低。
    /// </remarks>
    NativeToolCall = 0,

    /// <summary>
    /// 使用经典文本协议：工具清单写入提示词，模型以 Thought/Action/Observation 文本回复。
    /// </summary>
    /// <remarks>
    /// 面向不支持 function calling 的模型；参数需要从自然语言中解析，容错要求更高。
    /// </remarks>
    Textual = 1,

    /// <summary>
    /// 自动选择：依据模型提供方声明的能力在两种模式间择优。
    /// </summary>
    Auto = 2,
}
