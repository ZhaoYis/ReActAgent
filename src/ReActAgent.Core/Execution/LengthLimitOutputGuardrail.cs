using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 限制模型输出长度的校验护栏。
/// </summary>
public sealed class LengthLimitOutputGuardrail : IOutputGuardrail
{
    /// <summary>
    /// 使用运行参数中的输出长度上限初始化护栏。
    /// </summary>
    /// <param name="options">运行参数；上限小于等于零表示不限制。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public LengthLimitOutputGuardrail(IOptions<AgentOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        MaxChars = options.Value.MaxOutputChars;
    }

    /// <summary>
    /// 获取允许的最大字符数；小于等于零表示不限制。
    /// </summary>
    public int MaxChars { get; }

    /// <summary>
    /// 检查输出长度是否超出上限。
    /// </summary>
    /// <param name="output">模型产出的最终答案文本。</param>
    /// <returns>判定结果；超长时返回拒绝并给出上限。</returns>
    public GuardrailVerdict Evaluate(string output)
    {
        if (MaxChars <= 0 || string.IsNullOrEmpty(output))
        {
            return GuardrailVerdict.Allow;
        }

        if (output.Length > MaxChars)
        {
            return GuardrailVerdict.Deny(
                $"输出长度为 {output.Length} 字符，超过上限 {MaxChars} 字符。");
        }

        return GuardrailVerdict.Allow;
    }
}
