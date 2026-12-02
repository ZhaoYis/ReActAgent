using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Prompting;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证人设片段的构建规则。
/// </summary>
public sealed class SoulPromptBuilderTests
{
    [Fact]
    public void Build_点名加正文_按顺序输出两段()
    {
        var prompt = new SoulPromptBuilder()
            .WithIdentity("小艺")
            .WithDescription("你是一个严谨、可靠的通用智能助理。")
            .Build();

        prompt.Should().Be("你是「小艺」。\n\n你是一个严谨、可靠的通用智能助理。");
    }

    [Fact]
    public void Build_没有正文_只输出点名()
    {
        var prompt = new SoulPromptBuilder()
            .WithIdentity("小艺")
            .Build();

        prompt.Should().Be("你是「小艺」。");
    }

    [Fact]
    public void Build_正文为空_不产生空段落()
    {
        var prompt = new SoulPromptBuilder()
            .WithIdentity("小艺")
            .WithDescription("   ")
            .Build();

        prompt.Should().Be("你是「小艺」。");
    }

    [Fact]
    public void Build_名字为空_使用默认名()
    {
        var prompt = new SoulPromptBuilder()
            .WithIdentity("  ")
            .Build();

        prompt.Should().Contain(AgentSoul.DefaultName);
    }

    [Fact]
    public void Build_正文超出上限_截断并标注()
    {
        var prompt = new SoulPromptBuilder()
            .WithIdentity("小艺")
            .WithDescription(new string('长', SoulPromptBuilder.DefaultMaxChars + 100))
            .Build();

        prompt.Should().Contain("（已截断）");
        prompt.Length.Should().BeLessThan(SoulPromptBuilder.DefaultMaxChars + 100);
    }

    [Fact]
    public void Build_没有追加任何片段_返回空字符串()
    {
        new SoulPromptBuilder().Build().Should().BeEmpty();
    }

    [Fact]
    public void Build_正文原样保留换行与标点()
    {
        const string text = "第一行。\n第二行：\n- 条目一\n- 条目二";

        var prompt = new SoulPromptBuilder()
            .WithIdentity("小艺")
            .WithDescription(text)
            .Build();

        prompt.Should().Contain(text);
    }
}
