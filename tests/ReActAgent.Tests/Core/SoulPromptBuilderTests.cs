using ReActAgent.Core.Prompting;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证人设片段的构建规则。
/// </summary>
public sealed class SoulPromptBuilderTests
{
    [Fact]
    public void Build_有正文_原样输出()
    {
        var prompt = new SoulPromptBuilder()
            .WithDescription("你是「小艺」，一个严谨、可靠的通用智能助理。")
            .Build();

        prompt.Should().Be("你是「小艺」，一个严谨、可靠的通用智能助理。");
    }

    [Fact]
    public void Build_正文为空_不产生空段落()
    {
        var prompt = new SoulPromptBuilder()
            .WithDescription("   ")
            .Build();

        prompt.Should().BeEmpty();
    }

    [Fact]
    public void Build_没有追加任何片段_返回空字符串()
    {
        new SoulPromptBuilder().Build().Should().BeEmpty();
    }

    [Fact]
    public void Build_正文超出上限_截断并标注()
    {
        var prompt = new SoulPromptBuilder()
            .WithDescription(new string('长', SoulPromptBuilder.MaxDescriptionChars + 100))
            .Build();

        prompt.Should().Contain("（已截断）");
        prompt.Length.Should().BeLessThan(SoulPromptBuilder.MaxDescriptionChars + 100);
    }

    [Fact]
    public void Build_正文原样保留换行与标点()
    {
        const string text = "你是「小王」。\n\n第一行。\n第二行：\n- 条目一\n- 条目二";

        var prompt = new SoulPromptBuilder()
            .WithDescription(text)
            .Build();

        prompt.Should().Be(text);
    }
}
