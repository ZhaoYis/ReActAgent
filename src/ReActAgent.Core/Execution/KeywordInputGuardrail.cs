using ReActAgent.Abstractions;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 按关键词清单拒绝用户输入的准入护栏。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只做关键词匹配，不做语义理解；
/// 适合拦截明显越界的话题（例如宿主不允许讨论的敏感领域）。</para>
/// <para><b>匹配口径：</b>忽略大小写；命中任意一个关键词即拒绝。</para>
/// <para><b>失败条件：</b>不抛异常——命中即拒绝，未命中即放行。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public sealed class KeywordInputGuardrail : IInputGuardrail
{
    private readonly IReadOnlyList<string> _keywords;

    /// <summary>
    /// 使用给定的关键词清单初始化护栏。
    /// </summary>
    /// <param name="keywords">禁止出现的关键词；为空表示不拦截任何输入。</param>
    /// <exception cref="ArgumentNullException"><paramref name="keywords"/> 为 <see langword="null"/> 时抛出。</exception>
    public KeywordInputGuardrail(IEnumerable<string> keywords)
    {
        ArgumentNullException.ThrowIfNull(keywords);

        _keywords = keywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .ToArray();
    }

    /// <summary>
    /// 获取生效的关键词清单。
    /// </summary>
    public IReadOnlyList<string> Keywords => _keywords;

    /// <summary>
    /// 检查用户输入是否命中禁止关键词。
    /// </summary>
    /// <param name="input">用户的原始输入。</param>
    /// <returns>判定结果；命中时返回拒绝并给出命中的关键词。</returns>
    public GuardrailVerdict Evaluate(string input)
    {
        if (string.IsNullOrEmpty(input) || _keywords.Count == 0)
        {
            return GuardrailVerdict.Allow;
        }

        foreach (var keyword in _keywords)
        {
            if (input.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return GuardrailVerdict.Deny($"输入包含被禁止的关键词'{keyword}'。");
            }
        }

        return GuardrailVerdict.Allow;
    }
}
