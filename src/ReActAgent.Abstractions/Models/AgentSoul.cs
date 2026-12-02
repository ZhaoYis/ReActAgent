namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述智能体的人设（灵魂）。
/// </summary>
/// <remarks>
/// <para><b>语义：</b>灵魂回答"你是谁、你以什么姿态说话"，
/// 与"怎么做事"（ReAct 流程、工具、技能）正交。</para>
/// <para><b>形态：</b>刻意保持为<b>一段自由文本</b>，不拆成字段、也不拆成小节：
/// 名字（"你是「小艺」。"）与其它设定一样写在这段正文里。
/// 固定字段既冗余又限制表达力，一段话能覆盖同样的意思。</para>
/// <para><b>不可变性：</b>本类型为不可变值对象，所有属性均为 <c>init</c> 只读。</para>
/// <para><b>信任等级：</b>灵魂正文可能来自宿主配置文件或外部文件，属于不可信输入；
/// 装载方必须按 <see cref="MaxDescriptionChars"/> 截断后再交出来。</para>
/// </remarks>
public sealed record AgentSoul
{
    /// <summary>
    /// 人设正文的长度上限（字符）。
    /// </summary>
    /// <remarks>
    /// 人设正文会整段进入系统提示词，属于不可信输入，必须有界：
    /// 过长的人设会挤占上下文，也会稀释真正重要的工具准则。
    /// </remarks>
    public const int MaxDescriptionChars = 2000;

    /// <summary>
    /// 获取人设正文，即"关于你是谁"的那段描述。
    /// </summary>
    /// <remarks>
    /// <para>原样进入系统提示词，不做解析与改写：来自人设文件时，
    /// 文件内容整体就是这段正文。</para>
    /// <para>为空表示没有人设。装载方保证其长度不超过 <see cref="MaxDescriptionChars"/>。</para>
    /// </remarks>
    public string Description { get; init; } = string.Empty;
}
