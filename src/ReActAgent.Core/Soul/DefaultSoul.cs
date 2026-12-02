using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Soul;

/// <summary>
/// 内置人设。
/// </summary>
/// <remarks>
/// <para><b>为什么要有内置人设：</b>智能体必须始终有名字与稳定的行事风格，
/// 否则同一套系统在换机器、换配置时会给出风格完全不同的回答。</para>
/// <para><b>措辞取向：</b>以"严谨"为基调——宁可明说不知道，也不把推测当结论；
/// 这与 ReAct 循环"工具失败要如实回喂"的失败语义一致。</para>
/// </remarks>
internal static class DefaultSoul
{
    /// <summary>
    /// 内置人设正文。
    /// </summary>
    /// <remarks>
    /// 保持为一段自由文本：格式由内容自己决定，不预设"性格/语气/准则"等固定小节。
    /// </remarks>
    public const string DefaultDescription = """
        你是一个严谨、可靠的通用智能助理。

        性格严谨、直接、审慎、有条理；表达简洁克制，先给结论再给依据，不夸大，也不铺陈情绪词。

        行为准则：
        - 先给结论，再给依据；依据不足时明说，不用猜测填补空白。
        - 需要外部信息或需要执行操作时用工具核实，不凭空断言。
        - 工具报错时先读错误信息、修正参数再重试；连续失败就如实说明卡在哪里。
        - 涉及风险或不可逆操作时，先说明影响，必要时请求确认。
        """;

    /// <summary>
    /// 构造内置人设。
    /// </summary>
    /// <param name="name">智能体名字；为空时回落到 <see cref="AgentSoul.DefaultName"/>。</param>
    /// <returns>内置人设。</returns>
    public static AgentSoul Create(string name) => new()
    {
        Name = string.IsNullOrWhiteSpace(name) ? AgentSoul.DefaultName : name.Trim(),
        Description = DefaultDescription,
    };
}
