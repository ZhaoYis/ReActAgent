using ReActAgent.Abstractions;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 依据运行参数构造配置驱动的默认护栏。
/// </summary>
public static class GuardrailFactory
{
    /// <summary>
    /// 构造输入侧默认护栏。
    /// </summary>
    /// <param name="options">运行参数，提供关键词清单。</param>
    /// <returns>关键词拦截护栏集合；未配置关键词时为空集合。</returns>
    /// <remarks>
    /// 只在配置给出了约束时才创建实现：空的护栏集合意味着“每次判定都要多走一次调用”。
    /// </remarks>
    public static IReadOnlyList<IInputGuardrail> CreateInputGuardrails(AgentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.BlockedInputKeywords.Count == 0)
        {
            return [];
        }

        return [new KeywordInputGuardrail(options.BlockedInputKeywords)];
    }

    /// <summary>
    /// 构造输出侧默认护栏。
    /// </summary>
    /// <param name="options">运行参数，提供最终答案长度上限。</param>
    /// <returns>长度限制护栏集合；未配置上限时为空集合。</returns>
    public static IReadOnlyList<IOutputGuardrail> CreateOutputGuardrails(AgentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.MaxOutputChars <= 0)
        {
            return [];
        }

        return [new LengthLimitOutputGuardrail(options.MaxOutputChars)];
    }
}
