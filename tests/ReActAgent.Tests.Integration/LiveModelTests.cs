using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Termination;
using ReActAgent.OpenAI;
using ReActAgent.Tools;
using ReActAgent.Tools.BuiltIn;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tests.Integration;

/// <summary>
/// 针对真实模型服务的集成测试。
/// </summary>
/// <remarks>
/// 缺少 <c>OPENAI_API_KEY</c> / <c>OPENAI_BASE_URL</c> / <c>OPENAI_MODEL</c> 时自动跳过。
/// </remarks>
[Trait("Category", "Integration")]
public sealed class LiveModelTests
{
    [Fact]
    public async Task 真实模型_纯对话_返回非空最终答案()
    {
        var environment = LiveEnvironment.TryCreate();
        if (environment is null)
        {
            return;
        }

        var model = CreateModel(environment);
        var options = new AgentOptions { Stream = false, MaxIterations = 3 };

        var agent = CreateAgent(model, new ToolRegistry(), options);
        var result = await agent.RunAsync("用一句话介绍你自己，不要使用任何工具。");

        result.Content.Should().NotBeNullOrWhiteSpace();
        result.Iterations.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task 真实模型_调用计算器工具_得到正确结果()
    {
        var environment = LiveEnvironment.TryCreate();
        if (environment is null)
        {
            return;
        }

        var model = CreateModel(environment);
        var options = new AgentOptions { Stream = false, MaxIterations = 5 };

        var tools = new ToolRegistry();
        tools.Register(new CalculatorTool());

        var agent = CreateAgent(model, tools, options);
        var result = await agent.RunAsync("请计算 (123 + 456) * 7 的结果，必须使用 calculator 工具。");

        result.Content.Should().Contain("4977");
        result.Steps.Should().Contain(s => s.Phase == AgentStepPhase.Action && s.ToolName == "calculator");
    }

    [Fact]
    public async Task 真实模型_流式模式_产出最终答案()
    {
        var environment = LiveEnvironment.TryCreate();
        if (environment is null)
        {
            return;
        }

        var model = CreateModel(environment);
        var options = new AgentOptions { Stream = true, MaxIterations = 3 };
        var trace = new MemoryTraceSink();

        var agent = CreateAgent(model, new ToolRegistry(), options, trace);
        var result = await agent.RunAsync("用一句话说明什么是幂等性。");

        result.Content.Should().NotBeNullOrWhiteSpace();
        trace.Content.Should().NotBeNullOrWhiteSpace();
    }

    private static OpenAiChatModel CreateModel(LiveEnvironment environment) =>
        new(
            new HttpClient(),
            new OpenAiOptions
            {
                BaseUrl = environment.BaseUrl,
                ApiKey = environment.ApiKey,
                Model = environment.Model,
                TimeoutSeconds = 120,
            });

    private static ReActAgent.Core.ReActAgent CreateAgent(
        OpenAiChatModel model,
        IToolRegistry tools,
        AgentOptions options,
        ITraceSink? trace = null)
    {
        var strategy = ReasoningStrategyFactory.Create(ReActMode.NativeToolCall, model, options);

        var termination = new CompositeTerminationStrategy(
        [
            new FinalAnswerTerminationStrategy(),
            new MaxIterationsTerminationStrategy(options.MaxIterations),
        ]);

        var executor = new ToolExecutor(tools, new ToolExecutionOptions
        {
            Timeout = options.ToolTimeout,
            AllowParallel = options.ParallelToolCalls,
            MaxOutputChars = options.MaxToolOutputChars,
        });

        return new ReActAgent.Core.ReActAgent(
            strategy,
            tools,
            termination,
            executor,
            new ReActPromptBuilder(ReActMode.NativeToolCall),
            new ExponentialBackoffRetryPolicy(1, TimeSpan.FromSeconds(2)),
            options,
            trace ?? NullTraceSink.Instance);
    }
}
