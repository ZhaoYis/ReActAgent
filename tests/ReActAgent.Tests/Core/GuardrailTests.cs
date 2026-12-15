namespace ReActAgent.Tests.Core;

using Microsoft.Extensions.DependencyInjection;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;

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
            inputGuardrails: [new KeywordInputGuardrail(Options.Create(new AgentOptions { BlockedInputKeywords = ["违禁词"] }))]);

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
            inputGuardrails: [new KeywordInputGuardrail(Options.Create(new AgentOptions { BlockedInputKeywords = ["违禁词"] }))]);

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
            outputGuardrails: [new LengthLimitOutputGuardrail(Options.Create(new AgentOptions { MaxOutputChars = 10 }))]);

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
        var guardrail = new KeywordInputGuardrail(Options.Create(new AgentOptions()));

        guardrail.Evaluate("任意内容").IsAllowed.Should().BeTrue();
    }

    [Fact]
    public void LengthLimitOutputGuardrail_上限为零_不限制()
    {
        var guardrail = new LengthLimitOutputGuardrail(Options.Create(new AgentOptions { MaxOutputChars = 0 }));

        guardrail.Evaluate(new string('x', 10_000)).IsAllowed.Should().BeTrue();
    }

    [Fact]
    public void 护栏装配_配置了关键词_输入侧护栏拒绝命中输入()
    {
        var guardrails = ResolveInputGuardrails(new AgentOptions { BlockedInputKeywords = ["违禁词"] });

        guardrails.Should().ContainSingle();
        guardrails[0].Evaluate("包含违禁词的输入").IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void 护栏装配_未配置关键词_输入侧护栏放行一切()
    {
        // 护栏实现自身在清单为空时放行：不必按配置决定是否创建实例。
        var guardrails = ResolveInputGuardrails(new AgentOptions());

        guardrails.Should().ContainSingle();
        guardrails[0].Evaluate("任意输入").IsAllowed.Should().BeTrue();
    }

    [Fact]
    public void 护栏装配_配置了长度上限_输出侧护栏拒绝超长输出()
    {
        var guardrails = ResolveOutputGuardrails(new AgentOptions { MaxOutputChars = 10 });

        guardrails.Should().ContainSingle();
        guardrails[0].Evaluate(new string('x', 20)).IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void 护栏装配_未配置长度上限_输出侧护栏放行一切()
    {
        var guardrails = ResolveOutputGuardrails(new AgentOptions());

        guardrails.Should().ContainSingle();
        guardrails[0].Evaluate(new string('x', 20)).IsAllowed.Should().BeTrue();
    }

    /// <summary>
    /// 从组合根解析输入侧护栏。
    /// </summary>
    /// <param name="options">运行参数。</param>
    /// <returns>输入侧护栏集合。</returns>
    private static IReadOnlyList<IInputGuardrail> ResolveInputGuardrails(AgentOptions options)
    {
        var services = new ServiceCollection();

        services.AddReActAgent(o =>
        {
            o.BlockedInputKeywords = options.BlockedInputKeywords;
        });

        using var provider = services.BuildServiceProvider();

        return provider.GetServices<IInputGuardrail>().ToArray();
    }

    /// <summary>
    /// 从组合根解析输出侧护栏。
    /// </summary>
    /// <param name="options">运行参数。</param>
    /// <returns>输出侧护栏集合。</returns>
    private static IReadOnlyList<IOutputGuardrail> ResolveOutputGuardrails(AgentOptions options)
    {
        var services = new ServiceCollection();

        services.AddReActAgent(o =>
        {
            o.MaxOutputChars = options.MaxOutputChars;
        });

        using var provider = services.BuildServiceProvider();

        return provider.GetServices<IOutputGuardrail>().ToArray();
    }
}
