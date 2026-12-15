namespace ReActAgent.Tests.Core;

using ReActAgent.Core.Observability;

/// <summary>
/// 验证 token 用量到费用的估算逻辑。
/// </summary>
public sealed class CostEstimatorTests
{
    [Fact]
    public void Estimate_已知模型_按输入与输出分别计价()
    {
        var estimator = new CostEstimator(TestAgentFactory.Pricing(new Dictionary<string, ModelPrice>
        {
            ["test-model"] = new ModelPrice { InputPerMillion = 1.00m, OutputPerMillion = 2.00m },
        }));

        var usage = new TokenUsage { PromptTokens = 1_000_000, CompletionTokens = 500_000, TotalTokens = 1_500_000 };

        var cost = estimator.Estimate(usage, "test-model");

        cost.Should().Be(2.00m);
    }

    [Fact]
    public void Estimate_模型名带日期后缀_按前缀匹配到基础模型单价()
    {
        var estimator = new CostEstimator(TestAgentFactory.Pricing(new Dictionary<string, ModelPrice>
        {
            ["gpt-4o"] = new ModelPrice { InputPerMillion = 2.50m, OutputPerMillion = 10.00m },
        }));

        var usage = new TokenUsage { PromptTokens = 1_000_000, CompletionTokens = 0, TotalTokens = 1_000_000 };

        estimator.Estimate(usage, "gpt-4o-2024-08-06").Should().Be(2.50m);
    }

    [Fact]
    public void Estimate_未知模型_返回null而不是零()
    {
        var estimator = new CostEstimator(TestAgentFactory.Pricing(new Dictionary<string, ModelPrice>
        {
            ["known"] = new ModelPrice { InputPerMillion = 1.00m, OutputPerMillion = 1.00m },
        }));

        var usage = new TokenUsage { PromptTokens = 1000, CompletionTokens = 1000, TotalTokens = 2000 };

        estimator.Estimate(usage, "unknown-model").Should().BeNull();
    }

    [Fact]
    public void Estimate_没有用量或模型名_返回null()
    {
        var estimator = new CostEstimator(Options.Create(new PricingOptions()));

        estimator.Estimate(null, "gpt-4o").Should().BeNull();
        estimator.Estimate(new TokenUsage(), null).Should().BeNull();
    }

    [Fact]
    public void Estimate_内置表包含常见模型()
    {
        var estimator = new CostEstimator(Options.Create(new PricingOptions()));

        estimator.Prices.Should().ContainKey("gpt-4o");
        estimator.Prices.Should().ContainKey("gpt-4o-mini");
    }
}
