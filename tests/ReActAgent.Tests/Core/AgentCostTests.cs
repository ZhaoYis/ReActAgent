namespace ReActAgent.Tests.Core;

using ReActAgent.Core;
using ReActAgent.Core.Observability;

/// <summary>
/// 验证 Agent 结果中的费用估算。
/// </summary>
public sealed class AgentCostTests
{
    [Fact]
    public async Task RunAsync_模型已知_结果携带估算费用()
    {
        var model = new ScriptedChatModel().Enqueue(new ChatResponse { Content = "回答", Model = "gpt-4o-mini" });
        var estimator = new CostEstimator(TestAgentFactory.Pricing(new Dictionary<string, ModelPrice>
        {
            ["gpt-4o-mini"] = new ModelPrice { InputPerMillion = 1.00m, OutputPerMillion = 2.00m },
        }));

        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            costEstimator: estimator);

        var result = await agent.RunAsync("问题");

        result.EstimatedCost.Should().NotBeNull();
    }

    [Fact]
    public async Task RunAsync_未配置估算器_结果不含费用()
    {
        var model = new ScriptedChatModel().Enqueue(new ChatResponse { Content = "回答", Model = "gpt-4o-mini" });

        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false });

        var result = await agent.RunAsync("问题");

        result.EstimatedCost.Should().BeNull();
    }
}
