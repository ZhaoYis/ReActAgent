using ReActAgent.Abstractions;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 汇总工具执行阶段的可插拔协作者。
/// </summary>
/// <remarks>
/// <para><b>线程安全：</b>本类型不可变；其中的协作者由各自实现保证并发安全。</para>
/// </remarks>
/// <param name="Hooks">生命周期钩子；为 <see langword="null"/> 时不做任何拦截。</param>
/// <param name="HooksOptions">钩子的异常处理策略；为 <see langword="null"/> 时使用默认值。</param>
/// <param name="Confirmation">人工确认器；为 <see langword="null"/> 时需要确认的工具一律被拒绝。</param>
/// <param name="Grants">会话级授权记录；用于跳过已授权工具的重复确认。</param>
public sealed record ToolExecutionCollaborators(
    IAgentHooks? Hooks = null,
    AgentHooksOptions? HooksOptions = null,
    IConfirmationProvider? Confirmation = null,
    IToolGrantStore? Grants = null);
