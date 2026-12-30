using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Sessions;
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

        // (123 + 456) * 7 = 579 * 7 = 4053
        result.Content.Should().Contain("4053");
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

    [Fact]
    public async Task 真实模型_同一会话连续提问_第二次带上历史()
    {
        var environment = LiveEnvironment.TryCreate();
        if (environment is null)
        {
            return;
        }

        var model = CreateModel(environment);
        var options = new AgentOptions { Stream = false, MaxIterations = 3 };
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);

        var agent = CreateAgent(model, new ToolRegistry(), options, sessions: store);

        await agent.ResumeAsync("live-session", "我叫小明，请记住我的名字。");
        var second = await agent.ResumeAsync("live-session", "我叫什么名字？");

        second.Content.Should().Contain("小明");

        var session = await store.GetOrCreateAsync("live-session");
        session.Messages.Should().Contain(m => m.Role == ChatRole.User && m.Content.Contains("我叫小明"));
    }

    [Fact]
    public async Task 真实模型_读写沙箱文件_落盘成功且越权路径被拒()
    {
        var environment = LiveEnvironment.TryCreate();
        if (environment is null)
        {
            return;
        }

        var sandbox = Path.Combine(Path.GetTempPath(), $"live-sandbox-{Guid.NewGuid():N}");
        Directory.CreateDirectory(sandbox);

        try
        {
            var toolOptions = new ToolOptions { SandboxRoot = sandbox };
            var tools = new ToolRegistry();
            tools.Register(new WriteFileTool(Options.Create(toolOptions)));
            tools.Register(new ReadFileTool(Options.Create(toolOptions)));

            var model = CreateModel(environment);
            var options = new AgentOptions { Stream = false, MaxIterations = 6 };

            var agent = CreateAgent(model, tools, options);
            var result = await agent.RunAsync(
                "请把内容 \"hello-live\" 写入 sandbox 目录下的 live.txt，然后读出来确认。");

            result.Content.Should().NotBeNullOrWhiteSpace();
            File.Exists(Path.Combine(sandbox, "live.txt")).Should().BeTrue();

            // 越权路径必须被沙箱拒绝，不能写到临时目录之外。
            var escaped = Path.Combine(Path.GetTempPath(), $"escaped-{Guid.NewGuid():N}.txt");
            var readTool = new ReadFileTool(Options.Create(toolOptions));

            var act = async () => await readTool.ExecuteAsync(new ToolCall
            {
                Id = "c1",
                FunctionName = "read_file",
                ArgumentsJson = System.Text.Json.JsonSerializer.Serialize(new { path = escaped })
            });

            await act.Should().ThrowAsync<ToolExecutionException>();
        }
        finally
        {
            if (Directory.Exists(sandbox))
            {
                Directory.Delete(sandbox, true);
            }
        }
    }

    [Fact]
    public async Task 真实模型_纯对话_不触发任何工具()
    {
        var environment = LiveEnvironment.TryCreate();
        if (environment is null)
        {
            return;
        }

        var model = CreateModel(environment);
        var options = new AgentOptions { Stream = false, MaxIterations = 3 };
        var tools = new ToolRegistry();
        tools.Register(new CalculatorTool());

        var agent = CreateAgent(model, tools, options);
        var result = await agent.RunAsync("用一句话解释什么是幂等性，不要调用任何工具。");

        result.Steps.Should().NotContain(s => s.Phase == AgentStepPhase.Action);
    }

    private static OpenAiChatModel CreateModel(LiveEnvironment environment)
    {
        return new OpenAiChatModel(
            new HttpClient(),
            new OpenAiOptions
            {
                BaseUrl = environment.BaseUrl,
                ApiKey = environment.ApiKey,
                Model = environment.Model,
                TimeoutSeconds = 120
            });
    }

    private static ReActAgent.Core.ReActAgent CreateAgent(
        OpenAiChatModel model,
        IToolRegistry tools,
        AgentOptions options,
        ITraceSink? trace = null,
        ISessionStore? sessions = null)
    {
        var optionsAccessor = Options.Create(options);

        var executor = new ToolExecutor(tools, Options.Create(new ToolExecutionOptions
        {
            Timeout = options.ToolTimeout,
            AllowParallel = options.ParallelToolCalls,
            MaxOutputChars = options.MaxToolOutputChars
        }), new ToolCallGuard(null, null, null, null, null));

        return new ReActAgent.Core.ReActAgent(
            new ReasoningStrategyFactory(
                [
                    new NativeToolCallStrategy(model, optionsAccessor),
                    new TextualReasoningStrategy(model, optionsAccessor)
                ],
                optionsAccessor,
                model),
            tools,
            new DefaultTerminationStrategy(optionsAccessor),
            executor,
            new ReActPromptBuilder(optionsAccessor),
            new ExponentialBackoffRetryPolicy(optionsAccessor),
            optionsAccessor,
            trace ?? NullTraceSink.Instance,
            sessions is null
                ? null
                : new SessionStoreFactory(
                    [sessions],
                    Options.Create(new SessionOptions { Storage = sessions.Mode })));
    }
}
