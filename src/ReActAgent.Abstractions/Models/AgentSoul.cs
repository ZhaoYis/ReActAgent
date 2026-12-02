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
/// 渲染方必须对其长度做限制。</para>
/// </remarks>
public sealed record AgentSoul
{
    /// <summary>
    /// 获取人设正文，即"关于你是谁"的那段描述。
    /// </summary>
    /// <remarks>
    /// <para>原样进入系统提示词，不做解析与改写：来自人设文件时，
    /// 文件内容整体就是这段正文。</para>
    /// <para>为空表示没有人设。</para>
    /// </remarks>
    public string Description { get; init; } = string.Empty;
}
