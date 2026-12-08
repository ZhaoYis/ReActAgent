using ReActAgent.Abstractions;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 依据运行参数构造配置驱动的默认护栏。
/// </summary>
/// <remarks>
/// <para><b>为什么集中在这里：</b>主 Agent 与子代理都必须装配同一套护栏。
/// 两处各写一遍时，新增一项约束只要漏改一处就会静默失效——
/// 子代理会绕过主 Agent 已经生效的拦截。</para>
/// <para><b>边界：</b>本工厂只负责“由配置项直接推导”的护栏；
/// 宿主自行注册的 <see cref="IInputGuardrail"/> / <see cref="IOutputGuardrail"/>
/// 由各自行使职责把它们与默认护栏合并。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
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
