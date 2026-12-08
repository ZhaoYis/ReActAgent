namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;

/// <summary>
/// 验证护栏（输入准入、输出校验）与最终答案的密钥脱敏。
/// </summary>
public sealed class GuardrailTests
{
    [Fact]
    public async Task 输入命中护栏_任务被拒绝_模型不被调用()
    {
        var model = new Fakes.ScriptedChatModel();
        model.EnqueueText("不应被调用");

        var agent = Fakes.TestAgentFactory.Create(
            model,
            Fakes.ToolRegistryBuilder.Build(),
            inputGuardrails: [new KeywordInputGuardrail(["违禁词"])]);

        var act = () => agent.RunAsync("这个请求包含违禁词");

        await act.Should().ThrowAsync<GuardrailViolationException>()
            .WithMessage("*违禁词*");
        model.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task 输入未命中护栏_任务正常执行()
    {
        var model = new Fakes.ScriptedChatModel();
        model.EnqueueText("正常答案");

        var agent = Fakes.TestAgentFactory.Create(
            model,
            Fakes.ToolRegistryBuilder.Build(),
            inputGuardrails: [new KeywordInputGuardrail(["违禁词"])]);

        var result = await agent.RunAsync("一个正常问题");

        result.Content.Should().Be("正常答案");
    }

    [Fact]
    public async Task 输出超长_护栏拒绝_不返回半截答案()
    {
        var model = new Fakes.ScriptedChatModel();
        model.EnqueueText(new string('x', 100));

        var agent = Fakes.TestAgentFactory.Create(
            model,
            Fakes.ToolRegistryBuilder.Build(),
            outputGuardrails: [new LengthLimitOutputGuardrail(10)]);

        var act = () => agent.RunAsync("问题");

        await act.Should().ThrowAsync<GuardrailViolationException>()
            .WithMessage("*超过上限*");
    }

    [Fact]
    public async Task 输出含密钥_最终答案被脱敏()
    {
        // 假密钥在运行时拼接：源码里不出现形似真密钥的连续字符串。
        var fakeKey = "sk-" + new string('a', 24);

        var model = new Fakes.ScriptedChatModel();
        model.EnqueueText($"你的密钥是 {fakeKey} 请妥善保管。");

        var agent = Fakes.TestAgentFactory.Create(model, Fakes.ToolRegistryBuilder.Build());

        var result = await agent.RunAsync("问题");

        result.Content.Should().NotContain(fakeKey);
        result.Content.Should().Contain("***REDACTED***");
    }

    [Fact]
    public async Task 输出含密钥_轨迹步骤中的最终答案同样被脱敏()
    {
        var model = new Fakes.ScriptedChatModel();
        model.EnqueueText("token=abcdef123456 属于敏感信息");

        var agent = Fakes.TestAgentFactory.Create(model, Fakes.ToolRegistryBuilder.Build());

        var result = await agent.RunAsync("问题");

        var finalStep = result.Steps.Should().ContainSingle(s => s.Phase == AgentStepPhase.FinalAnswer).Subject;
        finalStep.FinalAnswer.Should().NotContain("abcdef123456");
    }

    [Fact]
    public async Task 输出不含敏感信息_答案原样返回()
    {
        var model = new Fakes.ScriptedChatModel();
        model.EnqueueText("今天天气不错。");

        var agent = Fakes.TestAgentFactory.Create(model, Fakes.ToolRegistryBuilder.Build());

        var result = await agent.RunAsync("问题");

        result.Content.Should().Be("今天天气不错。");
    }

    [Fact]
    public void KeywordInputGuardrail_关键词清单为空_放行一切()
    {
        var guardrail = new KeywordInputGuardrail([]);

        guardrail.Evaluate("任意内容").IsAllowed.Should().BeTrue();
    }

    [Fact]
    public void LengthLimitOutputGuardrail_上限为零_不限制()
    {
        var guardrail = new LengthLimitOutputGuardrail(0);

        guardrail.Evaluate(new string('x', 10_000)).IsAllowed.Should().BeTrue();
    }

    [Fact]
    public void GuardrailFactory_配置了关键词_生成输入侧护栏()
    {
        var guardrails = GuardrailFactory.CreateInputGuardrails(
            new AgentOptions { BlockedInputKeywords = ["违禁词"] });

        guardrails.Should().ContainSingle();
        guardrails[0].Evaluate("包含违禁词的输入").IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void GuardrailFactory_未配置关键词_不生成护栏()
    {
        // 空护栏集合意味着每次判定都少走一次调用：没有约束就不该创建实现。
        GuardrailFactory.CreateInputGuardrails(new AgentOptions()).Should().BeEmpty();
    }

    [Fact]
    public void GuardrailFactory_配置了长度上限_生成输出侧护栏()
    {
        var guardrails = GuardrailFactory.CreateOutputGuardrails(new AgentOptions { MaxOutputChars = 10 });

        guardrails.Should().ContainSingle();
        guardrails[0].Evaluate(new string('x', 20)).IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void GuardrailFactory_未配置长度上限_不生成护栏()
    {
        GuardrailFactory.CreateOutputGuardrails(new AgentOptions()).Should().BeEmpty();
    }
}
