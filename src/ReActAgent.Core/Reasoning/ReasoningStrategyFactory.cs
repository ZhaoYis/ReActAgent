using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 按推理模式创建对应的推理策略。
/// </summary>
/// <remarks>
/// 模式选择集中在这里，Agent 主循环中不出现任何与模式相关的分支，
/// 从而保证新增推理方式时无需改动主循环。
/// </remarks>
public static class ReasoningStrategyFactory
{
    /// <summary>
    /// 创建推理策略。
    /// </summary>
    /// <param name="mode">期望的推理模式。</param>
    /// <param name="model">模型客户端。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="provider">模型提供方；仅 <see cref="ReActMode.Auto"/> 需要。</param>
    /// <param name="loggerFactory">可选的日志工厂。</param>
    /// <returns>与模式匹配的推理策略实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public static IReasoningStrategy Create(
        ReActMode mode,
        IChatModel model,
        AgentOptions options,
        IModelProvider? provider = null,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(options);

        var effectiveMode = ResolveMode(mode, provider);

        IReasoningStrategy strategy = effectiveMode == ReActMode.Textual
            ? new TextualReasoningStrategy(model, options, loggerFactory?.CreateLogger<TextualReasoningStrategy>())
            : new NativeToolCallStrategy(model, options, loggerFactory?.CreateLogger<NativeToolCallStrategy>());

        // 规划与自检都是策略装饰器：主循环不感知它们的存在，
        // 关闭开关时行为与未开启完全一致。
        if (options.EnablePlanning)
        {
            strategy = new PlanAndExecuteStrategy(strategy);
        }

        if (options.EnableReflection)
        {
            strategy = new ReflectionStrategy(
                strategy,
                model,
                options,
                loggerFactory?.CreateLogger<ReflectionStrategy>());
        }

        return strategy;
    }

    /// <summary>
    /// 解析出实际生效的推理模式。
    /// </summary>
    /// <param name="mode">期望的推理模式。</param>
    /// <param name="provider">模型提供方；仅自动模式需要。</param>
    /// <returns>实际生效的模式。</returns>
    /// <remarks>
    /// 自动模式依据提供方声明的原生工具调用能力择优：
    /// 支持则用原生模式，否则退回文本模式。
    /// </remarks>
    private static ReActMode ResolveMode(ReActMode mode, IModelProvider? provider)
    {
        if (mode != ReActMode.Auto)
        {
            return mode;
        }

        return provider?.SupportsNativeToolCalls == true ? ReActMode.NativeToolCall : ReActMode.Textual;
    }
}
