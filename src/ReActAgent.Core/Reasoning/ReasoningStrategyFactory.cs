using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;

namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 按推理模式从已注册的策略中挑选，并按开关套上装饰的默认工厂。
/// </summary>
/// <remarks>
/// <para>候选策略由容器提供：新增一种推理方式只需实现
/// <see cref="IReasoningStrategy"/> 并声明自己的 <see cref="IReasoningStrategy.Mode"/>，
/// 工厂无需改动。</para>
/// <para>规划与反思是策略装饰器：关闭开关时行为与未开启完全一致。</para>
/// </remarks>
public sealed class ReasoningStrategyFactory : IReasoningStrategyFactory
{
    private readonly IReadOnlyList<IReasoningStrategy> _strategies;
    private readonly IOptions<AgentOptions> _options;
    private readonly IChatModel _model;
    private readonly IModelProvider? _provider;
    private readonly ILoggerFactory? _loggerFactory;

    /// <summary>
    /// 使用容器提供的候选策略与运行参数初始化工厂。
    /// </summary>
    /// <param name="strategies">候选策略集合；每个策略自述其推理模式。</param>
    /// <param name="options">运行参数；提供规划与反思开关。</param>
    /// <param name="model">模型客户端；自检装饰需要它发起复核请求。</param>
    /// <param name="provider">模型提供方；仅自动模式需要，为 <see langword="null"/> 时退回文本模式。</param>
    /// <param name="loggerFactory">可选的日志工厂。</param>
    /// <exception cref="ArgumentNullException"><paramref name="strategies"/>、<paramref name="options"/>
    /// 或 <paramref name="model"/> 为 <see langword="null"/> 时抛出。</exception>
    public ReasoningStrategyFactory(
        IEnumerable<IReasoningStrategy> strategies,
        IOptions<AgentOptions> options,
        IChatModel model,
        IModelProvider? provider = null,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(strategies);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(model);

        _strategies = strategies.Where(strategy => true).ToArray();
        _options = options;
        _model = model;
        _provider = provider;
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// 取出与给定推理模式匹配的策略。
    /// </summary>
    /// <param name="mode">目标推理模式；<see cref="ReActMode.Auto"/> 由工厂按模型能力择优。</param>
    /// <returns>与该模式匹配的策略，可能已套上规划与自检装饰。</returns>
    /// <exception cref="InvalidOperationException">
    /// 没有策略声明该模式时抛出。
    /// </exception>
    public IReasoningStrategy Create(ReActMode mode)
    {
        var effective = ResolveMode(mode);

        var strategy = _strategies.FirstOrDefault(candidate => candidate.Mode == effective)
                       ?? throw new InvalidOperationException(
                           $"没有注册推理模式 {effective} 对应的策略。可用策略：{DescribeAvailable()}。");

        return Decorate(strategy);
    }

    /// <summary>
    /// 按开关给基础策略套上规划与自检装饰。
    /// </summary>
    /// <param name="strategy">基础策略。</param>
    /// <returns>装饰后的策略；开关全关时原样返回。</returns>
    private IReasoningStrategy Decorate(IReasoningStrategy strategy)
    {
        var value = _options.Value;

        if (value.EnablePlanning)
        {
            strategy = new PlanAndExecuteStrategy(strategy);
        }

        if (value.EnableReflection)
        {
            strategy = new ReflectionStrategy(
                strategy,
                _model,
                _options,
                _loggerFactory?.CreateLogger<ReflectionStrategy>());
        }

        return strategy;
    }

    /// <summary>
    /// 解析出实际生效的推理模式。
    /// </summary>
    /// <param name="mode">期望的推理模式。</param>
    /// <returns>实际生效的模式。</returns>
    /// <remarks>
    /// 自动模式依据提供方声明的原生工具调用能力择优：
    /// 支持则用原生模式，否则退回文本模式。
    /// </remarks>
    private ReActMode ResolveMode(ReActMode mode)
    {
        return mode != ReActMode.Auto
            ? mode
            : _provider?.SupportsNativeToolCalls == true
                ? ReActMode.NativeToolCall
                : ReActMode.Textual;
    }

    /// <summary>
    /// 生成可用模式的清单文本。
    /// </summary>
    /// <returns>形如"NativeToolCall、Textual"的文本。</returns>
    private string DescribeAvailable()
    {
        return _strategies.Count == 0
            ? "（无）"
            : string.Join("、", _strategies.Select(strategy => strategy.Mode.ToString()));
    }
}
