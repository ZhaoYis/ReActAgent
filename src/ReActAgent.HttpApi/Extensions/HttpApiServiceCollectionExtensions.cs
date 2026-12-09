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
using ReActAgent.HttpApi.Agents;
using ReActAgent.HttpApi.Controllers;
using ReActAgent.HttpApi.Serialization;

namespace ReActAgent.HttpApi.Extensions;

/// <summary>
/// 提供 HTTP API 层的依赖注入装配入口。
/// </summary>
public static class HttpApiServiceCollectionExtensions
{
    /// <summary>
    /// 注册 HTTP API 层所需的协作者与控制器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// <para>宿主仍需自行注册模型客户端、工具与 Agent 引擎
    /// （<c>AddOpenAiChatModel</c>、<c>AddBuiltInTools</c>、<c>AddReActAgent</c>），
    /// 本方法只补上"按请求创建 Agent"与"映射控制器"这一层。</para>
    /// <para>控制器程序集被显式登记为应用部件：宿主入口程序集不同时，
    /// 依赖上下文推断可能找不到控制器。</para>
    /// </remarks>
    public static IServiceCollection AddReActHttpApi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddControllers()
            .AddApplicationPart(typeof(ChatController).Assembly)
            .AddJsonOptions(options => ReActApiJson.Apply(options.JsonSerializerOptions));

        services.TryAddSingleton<HttpApiAgentFactory>(provider => new HttpApiAgentFactory(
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
}
