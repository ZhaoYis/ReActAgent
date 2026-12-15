using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Soul;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证人设来源的装配规则：文件优先于内置人设。
/// </summary>
public sealed class SoulProviderTests
{
    [Fact]
    public void Current_未启用_返回null()
    {
        var provider = new SoulProvider(Options.Create(new SoulOptions { Enabled = false }));

        provider.Current().Should().BeNull();
    }

    [Fact]
    public void Current_无任何自定义_使用内置人设()
    {
        var provider = new SoulProvider(Options.Create(new SoulOptions()));

        var soul = provider.Current();

        soul.Should().NotBeNull();
        soul!.Description.Should().Contain("你是「小艺」");
        soul.Description.Should().Contain("严谨");
    }

    [Fact]
    public void Current_人设文件存在_文件内容整体作为正文()
    {
        using var sandbox = new TempSandbox();
        var path = sandbox.WriteFile("SOUL.md", "你是「小王」。\n\n认真，但不啰嗦。");

        var provider = new SoulProvider(Options.Create(new SoulOptions { Path = path }));

        var soul = provider.Current();

        soul.Should().NotBeNull();

        // 文件不做解析：正文就是文件内容，名字也由文件自己写。
        soul!.Description.Should().Be("你是「小王」。\n\n认真，但不啰嗦。");
    }

    [Fact]
    public void Current_路径指向目录_读取目录下的SOUL文件()
    {
        using var sandbox = new TempSandbox();
        sandbox.WriteFile("SOUL.md", "目录里的灵魂。");

        var provider = new SoulProvider(Options.Create(new SoulOptions { Path = sandbox.Root }));

        provider.Current()!.Description.Should().Be("目录里的灵魂。");
    }

    [Fact]
    public void Current_人设文件不存在_回落到内置人设()
    {
        using var sandbox = new TempSandbox();

        var provider = new SoulProvider(Options.Create(new SoulOptions { Path = Path.Combine(sandbox.Root, "缺失.md") }));

        provider.Current()!.Description.Should().Contain("你是「小艺」");
    }

    [Fact]
    public void Current_人设文件超出大小上限_回落到内置人设()
    {
        using var sandbox = new TempSandbox();
        var path = sandbox.WriteFile("SOUL.md", new string('x', 4096));

        var provider = new SoulProvider(Options.Create(new SoulOptions { Path = path, MaxFileBytes = 128 }));

        provider.Current()!.Description.Should().Contain("你是「小艺」");
    }

    [Fact]
    public void Current_人设正文超长_装载时即截断()
    {
        using var sandbox = new TempSandbox();
        var path = sandbox.WriteFile("SOUL.md", new string('长', AgentSoul.MaxDescriptionChars + 500));

        var provider = new SoulProvider(Options.Create(new SoulOptions { Path = path }));

        var description = provider.Current()!.Description;

        // 截断发生在装载处：调用方拿到的文本可以直接放进提示词。
        description.Should().Contain("（已截断）");
        description.Length.Should().BeLessThanOrEqualTo(AgentSoul.MaxDescriptionChars + 10);
    }

    [Fact]
    public void 构造_参数为null_抛出ArgumentNullException()
    {
        var act = () => new SoulProvider(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
