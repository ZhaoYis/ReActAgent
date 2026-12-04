namespace ReActAgent.Abstractions;

/// <summary>
/// 对用户输入做准入检查的护栏。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只判断"这段输入是否允许进入 Agent"，
/// 不负责改写输入，也不负责检查模型输出。</para>
/// <para><b>契约：</b>判定必须无副作用；判定为拒绝时，
/// 任务以 <see cref="Exceptions.GuardrailViolationException"/> 终止，
/// 不会调用模型。</para>
/// <para><b>线程安全：</b>实现必须保证并发调用安全。</para>
/// </remarks>
public interface IInputGuardrail
{
    /// <summary>
    /// 检查用户输入。
    /// </summary>
    /// <param name="input">用户的原始输入。</param>
    /// <returns>判定结果；放行时返回 <see cref="GuardrailVerdict.Allow"/>。</returns>
    GuardrailVerdict Evaluate(string input);
}
