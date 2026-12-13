using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 对模型最终输出做检查的护栏。
/// </summary>
public interface IOutputGuardrail
{
    /// <summary>
    /// 检查模型输出。
    /// </summary>
    /// <param name="output">模型产出的最终答案文本。</param>
    /// <returns>判定结果；放行时返回 <see cref="GuardrailVerdict.Allow"/>。</returns>
    GuardrailVerdict Evaluate(string output);
}
