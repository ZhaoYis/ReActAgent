using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 按关键词清单拒绝用户输入的准入护栏。
/// </summary>
public sealed class KeywordInputGuardrail : IInputGuardrail
{
    private readonly IReadOnlyList<string> _keywords;

    /// <summary>
    /// 使用运行参数中的关键词清单初始化护栏。
    /// </summary>
    /// <param name="options">运行参数；清单为空时护栏放行任何输入。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public KeywordInputGuardrail(IOptions<AgentOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _keywords = options.Value.BlockedInputKeywords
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
