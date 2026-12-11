namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Soul;
using ReActAgent.Core.Termination;
using ReActAgent.Mcp;
using ReActAgent.Tools;
using ReActAgent.Tools.Extensions;
using ReActAgent.Tools.Skills;

// 别名：命名空间 ReActAgent.Hosting.Shared 嵌在 ReActAgent 之下，
// 直接写 ReActAgent.Core 会先解析成类型名 ReActAgent。
using CoreReActAgent = ReActAgent.Core.ReActAgent;

/// <summary>
/// 提供子代理的装配入口。
/// </summary>
internal static class SubAgentExtensions
{
    /// <summary>
    /// 按配置注册子代理集合与委派工具。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">宿主差异点。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public static IServiceCollection AddSubAgentRegistry(
        this IServiceCollection services,
        IConfiguration configuration,
        HostServiceOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        // 子代理：配置里声明名称、职责与系统提示词；实例在首次被委派时才创建。
        var configs = configuration
            .GetSection(SubAgentConfig.SectionName)
            .Get<List<SubAgentConfig>>() ?? [];

        if (configs.Count == 0)
        {
            return services;
        }

        services.AddSubAgents(provider => configs
            .Where(config => !string.IsNullOrWhiteSpace(config.Name))
            .Select(config => new SubAgentRegistration(
                config.Name,
                config.Description ?? string.Empty,
                serviceProvider => CreateSubAgent(serviceProvider, config)))
            .ToArray());

        services.AddSubAgentTools();

        return services;
    }

    /// <summary>
    /// 创建一个子代理实例。
    /// </summary>
    /// <param name="provider">服务提供者，用于取模型与工具来源。</param>
    /// <param name="config">子代理配置。</param>
    /// <returns>构造好的子代理。</returns>
    /// <remarks>
    /// 子代理工具集合不包含委派与转交工具。
    /// </remarks>
    internal static IAgent CreateSubAgent(IServiceProvider provider, SubAgentConfig config)
    {
        var model = provider.GetRequiredService<IChatModel>();
        var agentOptions = provider.GetRequiredService<IOptions<AgentOptions>>().Value;

        var tools = new CompositeToolRegistry(ToolExtensions.CreateSharedToolRegistries(provider));

        // 子代理继承主 Agent 当前所有运行参数，仅单独覆盖系统提示词与名称。
        var options = agentOptions.Clone();

        if (!string.IsNullOrWhiteSpace(config.SystemPrompt))
        {
            options.SystemPrompt = config.SystemPrompt;
        }

        // 子代理的轨迹进入同一条流，记录上带子代理名以便区分归属。
        options.AgentName = config.Name;

        var termination = new CompositeTerminationStrategy(
        [
            new FinalAnswerTerminationStrategy(),
            new MaxIterationsTerminationStrategy(options.MaxIterations),
            new ConsecutiveErrorTerminationStrategy(options.MaxConsecutiveErrors),
        ]);

        // 子代理工具执行器使用与主 Agent 相同的钩子、审批策略与会话授权。
        var executor = ToolExecutorFactory.Create(
            provider,
            tools,
            new ToolExecutionOptions
            {
                Timeout = options.ToolTimeout,
                AllowParallel = options.ParallelToolCalls,
                MaxOutputChars = options.MaxToolOutputChars,
            });

        // 子代理共享主 Agent 的护栏、钩子与费用估算器。
        var collaborators = new AgentCollaborators(
            provider.GetService<IAgentHooks>(),
            provider.GetService<CostEstimator>(),
            provider.GetService<ISoulProvider>(),
            GuardrailFactory.CreateInputGuardrails(options),
            GuardrailFactory.CreateOutputGuardrails(options));

        return new CoreReActAgent(
            ReasoningStrategyFactory.Create(options.Mode, model, options),
            tools,
            termination,
            executor,
            new ReActPromptBuilder(options.Mode),
            new ExponentialBackoffRetryPolicy(options.MaxModelRetries, options.RetryBaseDelay),
            options,
            trace: new FilteringTraceSink(
                provider.GetRequiredService<ITraceSink>(),
                includeContentDeltas: false),
            collaborators: collaborators);
    }
}
