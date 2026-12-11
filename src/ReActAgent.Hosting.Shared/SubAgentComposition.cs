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
/// 装配可被委派的子代理。
/// </summary>
/// <remarks>
/// <para><b>只允许一层：</b>子代理的工具集合**不含委派与转交工具**。
/// 两个代理互相委派会让成本无界，因此委派只允许一层。</para>
/// <para><b>同源管控：</b>子代理的工具执行器、护栏、钩子与费用估算器
/// 都与主 Agent 走同一条装配路径，否则子代理会成为绕过它们的后门。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
internal static class SubAgentComposition
{
    /// <summary>
    /// 按配置注册子代理集合与委派工具。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">宿主差异点。</param>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public static void Add(
        IServiceCollection services,
        IConfiguration configuration,
        HostCompositionOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        // 子代理：配置里声明名称、职责与系统提示词；实例在首次被委派时才创建。
        var configs = configuration
            .GetSection(SubAgentOptions.SectionName)
            .Get<List<SubAgentConfig>>() ?? [];

        if (configs.Count == 0)
        {
            return;
        }

        var mcpRegistry = options.McpRegistry;

        services.AddSubAgents(provider => configs
            .Where(config => !string.IsNullOrWhiteSpace(config.Name))
            .Select(config => new SubAgentRegistration(
                config.Name,
                config.Description ?? string.Empty,
                serviceProvider => CreateSubAgent(serviceProvider, config, mcpRegistry)))
            .ToArray());

        services.AddSubAgentTools();
    }

    /// <summary>
    /// 创建一个子代理实例。
    /// </summary>
    /// <param name="provider">服务提供者，用于取模型与工具来源。</param>
    /// <param name="config">子代理配置。</param>
    /// <param name="mcpRegistry">MCP 工具注册表；为 <see langword="null"/> 时不并入。</param>
    /// <returns>构造好的子代理。</returns>
    /// <remarks>
    /// 子代理的工具集合**不含委派与转交工具**：
    /// 两个代理互相委派会让成本无界，因此委派只允许一层。
    /// </remarks>
    internal static IAgent CreateSubAgent(
        IServiceProvider provider,
        SubAgentConfig config,
        McpToolRegistry? mcpRegistry)
    {
        var model = provider.GetRequiredService<IChatModel>();
        var agentOptions = provider.GetRequiredService<IOptions<AgentOptions>>().Value;

        var toolRegistries = new List<IToolRegistry>
        {
            provider.GetRequiredService<ToolRegistry>(),
            provider.GetRequiredService<SkillToolRegistry>(),
        };

        if (mcpRegistry is not null)
        {
            toolRegistries.Add(mcpRegistry);
        }

        var tools = new CompositeToolRegistry(toolRegistries);

        // 子代理继承主 Agent 的全部运行参数，只单独覆盖系统提示词。
        // 逐字段手抄每加一个参数就会漏一个，新增项会静默不生效。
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

        // 工具执行器与主 Agent 走同一条装配路径：
        // 宿主钩子、审批策略与会话授权对子代理同样生效，
        // 否则子代理会成为绕过它们的后门。
        var executor = ToolExecutorFactory.Create(
            provider,
            tools,
            new ToolExecutionOptions
            {
                Timeout = options.ToolTimeout,
                AllowParallel = options.ParallelToolCalls,
                MaxOutputChars = options.MaxToolOutputChars,
            });

        // 护栏、钩子与费用估算器与主 Agent 同源：
        // 子代理不该成为绕过关键词拦截与输出长度限制的后门。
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
