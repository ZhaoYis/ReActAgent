using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 对用户输入做准入检查的护栏。
/// </summary>
public interface IInputGuardrail
{
    /// <summary>
    /// 检查用户输入。
    /// </summary>
    /// <param name="input">用户的原始输入。</param>
    /// <returns>判定结果；放行时返回 <see cref="GuardrailVerdict.Allow"/>。</returns>
    GuardrailVerdict Evaluate(string input);
}
