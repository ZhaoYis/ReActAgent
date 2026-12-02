using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Soul;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证人设来源的装配规则：文件优先于内联描述，内联描述优先于内置人设。
/// </summary>
public sealed class SoulProviderTests
{
    [Fact]
    public void Current_未启用_返回null()
    {
        var provider = new SoulProvider(new SoulOptions { Enabled = false });

        provider.Current().Should().BeNull();
    }

    [Fact]
    public void Current_无任何自定义_使用内置人设()
    {
        var provider = new SoulProvider(new SoulOptions());

        var soul = provider.Current();

        soul.Should().NotBeNull();
        soul!.Name.Should().Be(AgentSoul.DefaultName);
        soul.Description.Should().Contain("严谨");
    }

    [Fact]
    public void Current_配置了名字_名字生效且沿用内置人设()
    {
        var provider = new SoulProvider(new SoulOptions { Name = "小晚" });

        var soul = provider.Current();

        soul.Should().NotBeNull();
        soul!.Name.Should().Be("小晚");
        soul.Description.Should().Contain("严谨");
    }

    [Fact]
    public void Current_人设文件存在_文件内容整体作为正文()
    {
        using var sandbox = new TempSandbox();
        var path = sandbox.WriteFile("SOUL.md", "你是一只住在终端里的猫。\n\n认真，但不啰嗦。");

        var provider = new SoulProvider(new SoulOptions { Path = path });

        var soul = provider.Current();

        soul.Should().NotBeNull();
        soul!.Description.Should().Be("你是一只住在终端里的猫。\n\n认真，但不啰嗦。");

        // 文件不做解析：正文就是文件内容，名字仍由配置决定。
        soul.Name.Should().Be(AgentSoul.DefaultName);
    }

    [Fact]
    public void Current_路径指向目录_读取目录下的SOUL文件()
    {
        using var sandbox = new TempSandbox();
        sandbox.WriteFile("SOUL.md", "目录里的灵魂。");

        var provider = new SoulProvider(new SoulOptions { Path = sandbox.Root });

        provider.Current()!.Description.Should().Be("目录里的灵魂。");
    }

    [Fact]
    public void Current_人设文件不存在_回落到内置人设()
    {
        using var sandbox = new TempSandbox();

        var provider = new SoulProvider(new SoulOptions { Path = Path.Combine(sandbox.Root, "缺失.md") });

        provider.Current()!.Description.Should().Contain("严谨");
    }

    [Fact]
    public void Current_人设文件超出大小上限_回落到内置人设()
    {
        using var sandbox = new TempSandbox();
        var path = sandbox.WriteFile("SOUL.md", new string('x', 4096));

        var provider = new SoulProvider(new SoulOptions { Path = path, MaxFileBytes = 128 });

        provider.Current()!.Description.Should().Contain("严谨");
    }

    [Fact]
    public void Current_文件缺失_回落到内置人设()
    {
        using var sandbox = new TempSandbox();

        var provider = new SoulProvider(new SoulOptions { Path = Path.Combine(sandbox.Root, "缺失.md") });

        provider.Current()!.Description.Should().Contain("严谨");
    }

    [Fact]
    public void 构造_参数为null_抛出ArgumentNullException()
    {
        var act = () => new SoulProvider(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
