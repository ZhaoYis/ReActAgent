namespace ReActAgent.Core.Prompting;

/// <summary>
/// 构建系统提示词中的人设片段。
/// </summary>
/// <remarks>
/// <para><b>形态：</b>片段就是人设正文本身——名字（"你是「小艺」。"）与其它设定
/// 都写在正文里，构建器不额外拼接任何东西。</para>
/// <para><b>用法：</b>追加正文后调用 <see cref="Build"/>；未追加任何片段时返回空字符串，
/// 调用方据此判断"没有人设"。</para>
/// <para><b>线程安全：</b>构建器是有状态的，<b>不可</b>跨线程共享；
/// 每次构建用新实例即可。</para>
/// </remarks>
internal sealed class SoulPromptBuilder
{
    /// <summary>
    /// 人设正文的长度上限（字符）。
    /// </summary>
    /// <remarks>
    /// 人设正文来自配置或外部文件，属于不可信输入，必须有界：
    /// 过长的人设会挤占上下文，也会稀释真正重要的工具准则。
    /// </remarks>
    public const int MaxDescriptionChars = 2000;

    private readonly List<string> _sections = [];

    /// <summary>
    /// 追加人设正文片段。
    /// </summary>
    /// <param name="text">人设正文；为空时不追加任何片段。</param>
    /// <returns>当前构建器，便于链式调用。</returns>
    /// <remarks>
    /// 正文原样使用，超过长度上限时截断并标注——不做解析，也不重排内容。
    /// </remarks>
    public SoulPromptBuilder WithDescription(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return this;
        }

        var content = text.Trim();

        if (content.Length > MaxDescriptionChars)
        {
            content = string.Concat(content.AsSpan(0, MaxDescriptionChars), "…（已截断）");
        }

        _sections.Add(content);

        return this;
    }

    /// <summary>
    /// 构建出人设片段。
    /// </summary>
    /// <returns>人设片段；未追加任何片段时返回空字符串。</returns>
    public string Build() => string.Join("\n\n", _sections);
}
