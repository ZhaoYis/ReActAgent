using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Prompting;

/// <summary>
/// 构建系统提示词中的人设片段。
/// </summary>
/// <remarks>
/// <para><b>形态：</b>片段固定为两段——点名（"你是「小艺」。"）与人设正文。
/// 正文原样透传：来自人设文件时不做任何解析与改写。</para>
/// <para><b>用法：</b>按需追加片段后调用 <see cref="Build"/>；未追加任何片段时返回空字符串，
/// 调用方据此判断"没有人设"。</para>
/// <para><b>线程安全：</b>构建器是有状态的，<b>不可</b>跨线程共享；
/// 每次构建用新实例即可。</para>
/// </remarks>
public sealed class SoulPromptBuilder
{
    /// <summary>
    /// 人设正文的默认长度上限（字符）。
    /// </summary>
    /// <remarks>
    /// 人设正文来自配置或外部文件，属于不可信输入，必须有界：
    /// 过长的人设会挤占上下文，也会稀释真正重要的工具准则。
    /// </remarks>
    public const int DefaultMaxChars = 2000;

    private readonly List<string> _sections = [];
    private readonly int _maxChars;

    /// <summary>
    /// 初始化构建器。
    /// </summary>
    /// <param name="maxChars">人设正文的长度上限（字符）；小于等于 0 表示不限制。</param>
    public SoulPromptBuilder(int maxChars = DefaultMaxChars)
    {
        _maxChars = maxChars;
    }

    /// <summary>
    /// 追加点名片段，点明智能体的名字。
    /// </summary>
    /// <param name="name">智能体名字；为空时使用 <see cref="AgentSoul.DefaultName"/>。</param>
    /// <returns>当前构建器，便于链式调用。</returns>
    public SoulPromptBuilder WithIdentity(string? name)
    {
        var actual = string.IsNullOrWhiteSpace(name) ? AgentSoul.DefaultName : name.Trim();

        _sections.Add($"你是「{actual}」。");

        return this;
    }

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

        if (_maxChars > 0 && content.Length > _maxChars)
        {
            content = string.Concat(content.AsSpan(0, _maxChars), "…（已截断）");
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
