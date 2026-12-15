namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Sessions;

/// <summary>
/// 验证摘要事件与成本估算在轨迹中的落地。
/// </summary>
public sealed class SummaryTraceTests
{
    [Fact]
    public async Task SaveAsync_发生压缩_轨迹里出现摘要事件()
    {
        var trace = new MemoryTraceSink();
        var store = new SummarizingSessionStore(
            new InMemorySessionStore(Options.Create(new SessionOptions())),
            new StubSummarizer("摘要正文"),
            Options.Create(new SessionOptions { SummarizeAfterMessages = 3, KeepRecentMessages = 2 }),
            trace: trace);

        await store.SaveAsync(new AgentSession
        {
            SessionId = "s",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages =
            [
                ChatMessage.System("系统"),
                ChatMessage.User("第一轮"),
                ChatMessage.Assistant("回答一"),
                ChatMessage.User("第二轮"),
                ChatMessage.Assistant("回答二"),
            ],
        });

        var events = trace.Events.Where(e => e.Type == TraceEventType.SessionSummary).ToList();

        events.Should().ContainSingle();
        events[0].Summary.Should().Contain("摘要正文");
        events[0].Name.Should().Be("s");

        // 摘要不是观测：占用 Observation 字段会让下游误判事件语义。
        events[0].Observation.Should().BeNull();
    }

    [Fact]
    public async Task SaveAsync_开启保留原文_摘要与原始消息并存()
    {
        var store = new SummarizingSessionStore(
            new InMemorySessionStore(Options.Create(new SessionOptions())),
            new StubSummarizer("摘要正文"),
            Options.Create(new SessionOptions
            {
                SummarizeAfterMessages = 3,
                KeepRecentMessages = 2,
                KeepOriginalMessages = true,
            }));

        await store.SaveAsync(new AgentSession
        {
            SessionId = "s",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Messages =
            [
                ChatMessage.System("系统"),
                ChatMessage.User("第一轮"),
                ChatMessage.Assistant("回答一"),
                ChatMessage.User("第二轮"),
                ChatMessage.Assistant("回答二"),
            ],
        });

        var loaded = await store.GetOrCreateAsync("s");

        loaded.Messages.Should().Contain(m => m.Content.Contains("摘要正文"));
        loaded.Messages.Should().Contain(m => m.Content == "第一轮");
    }

    [Fact]
    public async Task RunAsync_配置估算器_最终答案步骤与轨迹事件都带成本()
    {
        var trace = new MemoryTraceSink();
        var model = new ScriptedChatModel().Enqueue(new ChatResponse { Content = "回答", Model = "gpt-4o-mini" });
        var estimator = new CostEstimator(TestAgentFactory.Pricing(new Dictionary<string, ModelPrice>
        {
            ["gpt-4o-mini"] = new ModelPrice { InputPerMillion = 1.00m, OutputPerMillion = 2.00m },
        }));

        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            trace: trace,
            costEstimator: estimator);

        var result = await agent.RunAsync("问题");

        result.EstimatedCost.Should().NotBeNull();

        var finalStep = result.Steps.Last();
        finalStep.EstimatedCost.Should().NotBeNull();

        var turnEnd = trace.Events.Single(e => e.Type == TraceEventType.TurnEnd);
        turnEnd.EstimatedCost.Should().NotBeNull();
    }

    private sealed class StubSummarizer : IMessageSummarizer
    {
        private readonly string _summary;

        public StubSummarizer(string summary)
        {
            _summary = summary;
        }

        public Task<string> SummarizeAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default) =>
            Task.FromResult(_summary);
    }
}
