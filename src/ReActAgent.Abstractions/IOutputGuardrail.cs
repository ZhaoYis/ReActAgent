namespace ReActAgent.Abstractions;

/// <summary>
/// 对模型最终输出做检查的护栏。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只判断"这段输出是否允许交给用户"，
/// 不负责改写输出，也不负责检查用户输入。</para>
/// <para><b>契约：</b>判定必须无副作用；判定为拒绝时，
/// 任务以 <see cref="Exceptions.GuardrailViolationException"/> 终止，
/// 不会把被拒绝的内容作为最终答案返回。</para>
/// <para><b>线程安全：</b>实现必须保证并发调用安全。</para>
/// </remarks>
public interface IOutputGuardrail
{
    /// <summary>
    /// 检查模型输出。
    /// </summary>
    /// <param name="output">模型产出的最终答案文本。</param>
    /// <returns>判定结果；放行时返回 <see cref="GuardrailVerdict.Allow"/>。</returns>
    GuardrailVerdict Evaluate(string output);
}
