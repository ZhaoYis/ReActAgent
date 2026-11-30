using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Termination;

namespace ReActAgent.Core.Extensions;

/// <summary>
/// 提供 ReAct 引擎的依赖注入装配入口。
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// 注册 ReAct 智能体及其协作者。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">用于配置 <see cref="AgentOptions"/> 的委托。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// 本方法只注册与具体模型协议无关的部分；
    /// 模型客户端需另行通过对应协议的扩展方法注册。
    /// </remarks>
    public static IServiceCollection AddReActAgent(
        this IServiceCollection services,
        Action<AgentOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<AgentOptions>()
            .Configure(options => configure?.Invoke(options));

        services.AddOptions<ToolExecutionOptions>()
            .Configure<IOptions<AgentOptions>>((execution, agent) =>
            {
                execution.Timeout = agent.Value.ToolTimeout;
                execution.AllowParallel = agent.Value.ParallelToolCalls;
                execution.MaxOutputChars = agent.Value.MaxToolOutputChars;
            });

        services.TryAddSingleton<ITraceSink>(NullTraceSink.Instance);

        services.TryAddSingleton<IPromptBuilder>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            return new ReActPromptBuilder(options.Mode);
        });

        services.TryAddSingleton<IRetryPolicy>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            var logger = provider.GetRequiredService<ILogger<ExponentialBackoffRetryPolicy>>();
            return new ExponentialBackoffRetryPolicy(options.MaxModelRetries, options.RetryBaseDelay, logger: logger);
        });

        services.TryAddSingleton<ITerminationStrategy>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            return new CompositeTerminationStrategy(
            [
                new FinalAnswerTerminationStrategy(),
                new MaxIterationsTerminationStrategy(options.MaxIterations),
                new ConsecutiveErrorTerminationStrategy(options.MaxConsecutiveErrors),
            ]);
        });

        services.TryAddSingleton<ToolExecutor>(provider =>
        {
            var registry = provider.GetRequiredService<IToolRegistry>();
            var options = provider.GetRequiredService<IOptions<ToolExecutionOptions>>().Value;
            var logger = provider.GetRequiredService<ILogger<ToolExecutor>>();
            return new ToolExecutor(registry, options, logger);
        });

        services.TryAddSingleton<IReasoningStrategy>(provider =>
        {
            var model = provider.GetRequiredService<IChatModel>();
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            var providerInfo = provider.GetService<IModelProvider>();
            var loggerFactory = provider.GetRequiredService<ILoggerFactory>();
            return ReasoningStrategyFactory.Create(options.Mode, model, options, providerInfo, loggerFactory);
        });

        services.TryAddSingleton<IAgent>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;
            var logger = provider.GetRequiredService<ILogger<ReActAgent>>();

            return new ReActAgent(
                provider.GetRequiredService<IReasoningStrategy>(),
                provider.GetRequiredService<IToolRegistry>(),
                provider.GetRequiredService<ITerminationStrategy>(),
                provider.GetRequiredService<ToolExecutor>(),
                provider.GetRequiredService<IPromptBuilder>(),
                provider.GetRequiredService<IRetryPolicy>(),
                options,
                provider.GetRequiredService<ITraceSink>(),
                provider.GetService<ISessionStore>(),
                logger);
        });

        return services;
    }
}
