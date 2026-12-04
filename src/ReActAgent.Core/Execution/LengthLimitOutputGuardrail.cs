using ReActAgent.Abstractions;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 限制模型输出长度的校验护栏。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只检查长度，不判断内容质量。</para>
/// <para><b>失败条件：</b>不抛异常——超长即拒绝，未超长即放行。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public sealed class LengthLimitOutputGuardrail : IOutputGuardrail
{
    /// <summary>
    /// 使用给定的长度上限初始化护栏。
    /// </summary>
    /// <param name="maxChars">允许的最大字符数；小于等于零表示不限制。</param>
    public LengthLimitOutputGuardrail(int maxChars)
    {
        MaxChars = maxChars;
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
