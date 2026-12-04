using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Termination;

namespace ReActAgent.Hosting;

/// <summary>
/// 提供服务化宿主的装配入口。
/// </summary>
public static class HostingExtensions
{
    /// <summary>
    /// 注册服务化宿主所需的协作者。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// 宿主仍需自行注册模型客户端、工具与 Agent 引擎
    /// （<c>AddOpenAiChatModel</c>、<c>AddBuiltInTools</c>、<c>AddReActAgent</c>），
    /// 本方法只补上"按请求创建 Agent"这一层。
    /// </remarks>
    public static IServiceCollection AddReActHosting(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<HostingAgentFactory>(provider => new HostingAgentFactory(
            provider.GetRequiredService<IReasoningStrategy>(),
            provider.GetRequiredService<IToolRegistry>(),
            provider.GetRequiredService<ITerminationStrategy>(),
            provider.GetRequiredService<ToolExecutor>(),
            provider.GetRequiredService<IPromptBuilder>(),
            provider.GetRequiredService<IRetryPolicy>(),
            provider.GetRequiredService<IOptions<AgentOptions>>(),
            provider.GetService<ISessionStore>(),
            new AgentCollaborators(
                provider.GetService<IAgentHooks>(),
                provider.GetService<CostEstimator>(),
                provider.GetService<ISoulProvider>()),
            provider.GetRequiredService<ILoggerFactory>()));

        return services;
    }

    /// <summary>
    /// 把对话端点映射到应用上。
    /// </summary>
    /// <param name="app">应用实例。</param>
    /// <returns>同一应用实例，便于链式调用。</returns>
    public static WebApplication MapReActHosting(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.MapChatEndpoints();
    }
}
