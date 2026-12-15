using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证技能清单注入提示词的行为。
/// </summary>
public sealed class SkillAwarePromptBuilderTests
{
    [Fact]
    public void BuildSystemPrompt_没有技能_与内部构建器逐字节相同()
    {
        var options = Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall });
        var inner = new ReActPromptBuilder(options);
        var builder = new SkillAwarePromptBuilder(new ReActPromptBuilder(options), new EmptySkillProvider());

        var prompt = builder.BuildSystemPrompt([]);

        prompt.Should().Be(inner.BuildSystemPrompt([]));
    }

    [Fact]
    public void BuildSystemPrompt_有技能_追加技能清单与加载指引()
    {
        var builder = new SkillAwarePromptBuilder(
            new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall })),
            new StubSkillProvider(
            [
                new AgentSkill { Name = "demo-skill", Description = "演示技能", Body = "正文" },
            ]));

        var prompt = builder.BuildSystemPrompt([]);

        prompt.Should().Contain("可用技能：");
        prompt.Should().Contain("1. demo-skill —— 演示技能");
        prompt.Should().Contain("load_skill");
    }

    [Fact]
    public void BuildSystemPrompt_多个技能_按提供顺序编号()
    {
        var builder = new SkillAwarePromptBuilder(
            new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall })),
            new StubSkillProvider(
            [
                new AgentSkill { Name = "skill-a", Description = "技能 A", Body = "正文" },
                new AgentSkill { Name = "skill-b", Description = "技能 B", Body = "正文" },
            ]));

        var prompt = builder.BuildSystemPrompt([]);

        prompt.Should().Contain("1. skill-a —— 技能 A");
        prompt.Should().Contain("2. skill-b —— 技能 B");
    }

    [Fact]
    public void BuildSystemPrompt_技能说明为空_该技能不进入清单()
    {
        var builder = new SkillAwarePromptBuilder(
            new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall })),
            new StubSkillProvider(
            [
                new AgentSkill { Name = "no-desc", Description = string.Empty, Body = "正文" },
                new AgentSkill { Name = "skill-b", Description = "技能 B", Body = "正文" },
            ]));

        var prompt = builder.BuildSystemPrompt([]);

        prompt.Should().NotContain("no-desc");
        prompt.Should().Contain("1. skill-b —— 技能 B");
    }

    [Fact]
    public void BuildSystemPrompt_所有技能说明都为空_与内部构建器逐字节相同()
    {
        var options = Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall });
        var inner = new ReActPromptBuilder(options);
        var builder = new SkillAwarePromptBuilder(
            new ReActPromptBuilder(options),
            new StubSkillProvider([new AgentSkill { Name = "no-desc", Description = string.Empty, Body = "正文" }]));

        builder.BuildSystemPrompt([]).Should().Be(inner.BuildSystemPrompt([]));
    }

    [Fact]
    public void BuildSystemPrompt_文本模式_技能清单同样追加()
    {
        var builder = new SkillAwarePromptBuilder(
            new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.Textual })),
            new StubSkillProvider([new AgentSkill { Name = "demo", Description = "演示", Body = "正文" }]));

        var prompt = builder.BuildSystemPrompt([]);

        prompt.Should().Contain("Final Answer:");
        prompt.Should().Contain("可用技能：");
    }

    [Fact]
    public void BuildSystemPrompt_技能正文不进入提示词_只注入元数据()
    {
        var builder = new SkillAwarePromptBuilder(
            new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall })),
            new StubSkillProvider([new AgentSkill { Name = "demo", Description = "演示", Body = "这是很长的正文内容" }]));

        var prompt = builder.BuildSystemPrompt([]);

        prompt.Should().NotContain("这是很长的正文内容");
    }

    [Fact]
    public void 构造_参数为null_抛出ArgumentNullException()
    {
        var innerAct = () => new SkillAwarePromptBuilder(null!, new EmptySkillProvider());
        innerAct.Should().Throw<ArgumentNullException>();

        var skillsAct = () => new SkillAwarePromptBuilder(
            new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall })),
            null!);
        skillsAct.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// 固定内容的技能来源替身。
    /// </summary>
    private sealed class StubSkillProvider : ISkillProvider
    {
        private readonly IReadOnlyList<AgentSkill> _skills;

        public StubSkillProvider(IReadOnlyList<AgentSkill> skills) => _skills = skills;

        public IReadOnlyList<AgentSkill> List() => _skills;

        public AgentSkill? Find(string name) =>
            _skills.FirstOrDefault(skill => string.Equals(skill.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 不含任何技能的来源替身。
    /// </summary>
    private sealed class EmptySkillProvider : ISkillProvider
    {
        public IReadOnlyList<AgentSkill> List() => [];

        public AgentSkill? Find(string name) => null;
    }
}
