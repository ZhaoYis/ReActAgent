using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Tools.Skills;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证技能工具注册表的行为。
/// </summary>
public sealed class SkillToolRegistryTests
{
    [Fact]
    public void 构造_包含load_skill工具_定义中可见该工具()
    {
        var options = new SkillOptions { Enabled = true };
        var registry = new SkillToolRegistry(
            new LoadSkillTool(new FileSystemSkillProvider(Options.Create(options)), Options.Create(options)),
            Options.Create(options));

        registry.Count.Should().Be(1);
        registry.Definitions.Should().ContainSingle();
        registry.Definitions[0].Function.Name.Should().Be("load_skill");
        registry.Contains("load_skill").Should().BeTrue();
    }

    [Fact]
    public void 空注册表_不产出任何定义()
    {
        var registry = SkillToolRegistry.Empty();

        registry.Count.Should().Be(0);
        registry.Definitions.Should().BeEmpty();
        registry.Contains("load_skill").Should().BeFalse();
    }

    [Fact]
    public void Resolve_工具存在_返回对应实例()
    {
        var options = new SkillOptions { Enabled = true };
        var registry = new SkillToolRegistry(
            new LoadSkillTool(new FileSystemSkillProvider(Options.Create(options)), Options.Create(options)),
            Options.Create(options));

        var tool = registry.Resolve("load_skill");

        tool.Name.Should().Be("load_skill");
    }

    [Fact]
    public void Resolve_工具不存在_抛出ToolNotFoundException()
    {
        var registry = SkillToolRegistry.Empty();

        var act = () => registry.Resolve("missing");

        act.Should().Throw<ToolNotFoundException>();
    }

    [Fact]
    public void Resolve_名称为空_抛出ToolNotFoundException()
    {
        var registry = SkillToolRegistry.Empty();

        var act = () => registry.Resolve(string.Empty);

        act.Should().Throw<ToolNotFoundException>();
    }

    [Fact]
    public void 构造_工具集合为null_抛出ArgumentNullException()
    {
        var act = () => new SkillToolRegistry(null!, Options.Create(new SkillOptions()));

        act.Should().Throw<ArgumentNullException>();
    }
}
