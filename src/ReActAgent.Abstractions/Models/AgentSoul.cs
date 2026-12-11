namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述智能体的人设。
/// </summary>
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
