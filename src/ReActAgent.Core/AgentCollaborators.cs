using ReActAgent.Abstractions;
using ReActAgent.Core.Observability;

namespace ReActAgent.Core;

/// <summary>
/// 汇总 Agent 运行期的可插拔协作者。
/// </summary>
/// <remarks>
/// <para><b>为什么打包：</b>钩子、费用估算器与灵魂来源都是"可选的策略实现"，
/// 逐个作为构造参数会让 <see cref="ReActAgent"/> 的参数列表持续膨胀。
/// 打包成不可变记录后，新增协作者不再改动构造签名。</para>
/// <para><b>线程安全：</b>本类型不可变；其中的协作者由各自实现保证并发安全。</para>
/// </remarks>
/// <param name="Hooks">生命周期钩子；为 <see langword="null"/> 时不做任何拦截。</param>
/// <param name="CostEstimator">费用估算器；为 <see langword="null"/> 时不给出费用估算。</param>
/// <param name="Souls">灵魂来源；为 <see langword="null"/> 时系统提示词不含人设。</param>
/// <param name="InputGuardrails">输入侧护栏；为空集合时不检查用户输入。</param>
/// <param name="OutputGuardrails">输出侧护栏；为空集合时不检查模型输出。</param>
public sealed record AgentCollaborators(
    IAgentHooks? Hooks = null,
    CostEstimator? CostEstimator = null,
    ISoulProvider? Souls = null,
    IReadOnlyList<IInputGuardrail>? InputGuardrails = null,
    IReadOnlyList<IOutputGuardrail>? OutputGuardrails = null);
