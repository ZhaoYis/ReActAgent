namespace ReActAgent.Core.Reasoning.Textual;

/// <summary>
/// 标识文本 ReAct 协议中的一个协议关键字。
/// </summary>
internal enum TextualKeyword
{
    /// <summary>非协议关键字的普通文本行。</summary>
    None = 0,

    /// <summary><c>Thought:</c>，模型的思考。</summary>
    Thought = 1,

    /// <summary><c>Action:</c>，工具名称。</summary>
    Action = 2,

    /// <summary><c>Action Input:</c>，工具参数。</summary>
    ActionInput = 3,

    /// <summary><c>Observation:</c>，工具执行结果（由本地回填，模型侧出现时忽略）。</summary>
    Observation = 4,

    /// <summary><c>Final Answer:</c>，最终答案。</summary>
    FinalAnswer = 5,
}
