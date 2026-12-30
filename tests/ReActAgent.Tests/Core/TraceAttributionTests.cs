using ReActAgent.Core.Execution;

namespace ReActAgent.Tests.Core;

using ReActAgent.Core;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Resilience;

/// <summary>
/// 验证轨迹记录的来源标注。
/// </summary>
/// <remarks>
/// 多个执行体的记录进入同一条流时，没有来源字段就无法归属，
/// 工具调用与结果也会配错。
/// </remarks>
public sealed class TraceAttributionTests
{
    [Fact]
    public async Task 配置了代理名_步骤与事件都带来源()
    {
        var trace = new MemoryTraceSink();
        var model = new ScriptedChatModel();
        model.EnqueueText("答案");

        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(),
            new AgentOptions { AgentName = "researcher" },
            trace: trace);

        await agent.RunAsync("问题");

        trace.Steps.Should().NotBeEmpty();
        trace.Steps.Should().OnlyContain(step => step.AgentName == "researcher");

        trace.Events.Should().NotBeEmpty();
        trace.Events.Should().OnlyContain(e => e.AgentName == "researcher");
    }

    [Fact]
    public async Task 未配置代理名_不写来源字段()
    {
        // 主代理默认不命名：既有轨迹文件的形态因此完全不变。
        var trace = new MemoryTraceSink();
        var model = new ScriptedChatModel();
        model.EnqueueText("答案");

        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build(), trace: trace);

        await agent.RunAsync("问题");

        trace.Steps.Should().NotBeEmpty();
        trace.Steps.Should().OnlyContain(step => step.AgentName == null);

        trace.Events.Should().NotBeEmpty();
        trace.Events.Should().OnlyContain(e => e.AgentName == null);
    }

    [Fact]
    public void 记录已显式指定来源_不被默认名覆盖()
    {
        // 调用方显式指定的值优先于 Agent 的默认名。
        var trace = new MemoryTraceSink();
        var agent = new ProbeAgent(new AgentOptions { AgentName = "researcher" }, trace);

        agent.Publish(new TraceEvent
        {
            Type = TraceEventType.TurnStart,
            Timestamp = DateTimeOffset.UtcNow,
            AgentName = "显式指定"
        });

        agent.Publish(new AgentStep
        {
            Iteration = 0,
            Phase = AgentStepPhase.Reasoning,
            AgentName = "显式指定"
        });

        trace.Events.Should().ContainSingle().Which.AgentName.Should().Be("显式指定");
        trace.Steps.Should().ContainSingle().Which.AgentName.Should().Be("显式指定");
    }

    [Fact]
    public void 运行参数复制_代理名被复制()
    {
        // 复制运行参数时，代理名必须一起复制：
        // 漏复制会让派生配置的记录失去归属。
        var options = new AgentOptions { AgentName = "researcher" };

        options.Clone().AgentName.Should().Be("researcher");
    }

    /// <summary>
    /// 只用于暴露受保护发出口的测试替身。
    /// </summary>
    private sealed class ProbeAgent : AgentBase
    {
        public ProbeAgent(AgentOptions options, ITraceSink trace)
            : base(
                Microsoft.Extensions.Options.Options.Create(options),
                ToolRegistryBuilder.Build(),
                new ReActPromptBuilder(Microsoft.Extensions.Options.Options.Create(options)),
                new ExponentialBackoffRetryPolicy(Microsoft.Extensions.Options.Options.Create(options)),
                trace: trace)
        {
        }

        public override Task<AgentResult> RunAsync(string userInput, CancellationToken ct = default)
        {
            return Task.FromResult(new AgentResult { Content = string.Empty });
        }

        public override Task<AgentResult> ResumeAsync(string sessionId, string userInput,
            CancellationToken ct = default)
        {
            return Task.FromResult(new AgentResult { Content = string.Empty });
        }

        public void Publish(TraceEvent traceEvent)
        {
            EmitEvent(traceEvent);
        }

        public void Publish(AgentStep step)
        {
            EmitStep(step);
        }
    }
}
