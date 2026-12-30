using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Tools.Extensions;
using ReActAgent.Tools.Skills;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证技能支持的依赖注入装配。
/// </summary>
public sealed class SkillServiceCollectionExtensionsTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "reactagent-skills-di",
        Guid.NewGuid().ToString("n"));

    public SkillServiceCollectionExtensionsTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void AddSkills_能解析出技能来源与技能工具注册表()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSkills()
            .BuildServiceProvider();

        provider.GetService<ISkillProvider>().Should().NotBeNull();
        provider.GetService<SkillToolRegistry>().Should().NotBeNull();
    }

    [Fact]
    public void AddSkills_技能未启用_注册表不含load_skill工具()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSkills()
            .BuildServiceProvider();

        var registry = provider.GetRequiredService<SkillToolRegistry>();

        registry.Count.Should().Be(0);
        registry.Definitions.Should().BeEmpty();
    }

    [Fact]
    public void AddSkills_技能已启用_注册表含load_skill工具()
    {
        WriteSkill();

        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSkills(options =>
            {
                options.Enabled = true;
                options.Directories.Add(_root);
            })
            .BuildServiceProvider();

        var registry = provider.GetRequiredService<SkillToolRegistry>();

        registry.Count.Should().Be(1);
        registry.Definitions[0].Function.Name.Should().Be("load_skill");
    }

    [Fact]
    public void AddSkills_技能已启用_技能来源能查到技能()
    {
        WriteSkill();

        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSkills(options =>
            {
                options.Enabled = true;
                options.Directories.Add(_root);
            })
            .BuildServiceProvider();

        var skills = provider.GetRequiredService<ISkillProvider>();

        skills.List().Should().HaveCount(1);
        skills.Find("di-skill").Should().NotBeNull();
    }

    [Fact]
    public void AddSkills_技能未启用_技能来源为空()
    {
        WriteSkill();

        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSkills(options => options.Directories.Add(_root))
            .BuildServiceProvider();

        provider.GetRequiredService<ISkillProvider>().List().Should().BeEmpty();
    }

    [Fact]
    public void AddSkills_配置选项_选项按配置生效()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSkills(options =>
            {
                options.MaxSkills = 3;
                options.MaxBodyChars = 100;
                options.ExposeResources = true;
            })
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<SkillOptions>>().Value;

        options.MaxSkills.Should().Be(3);
        options.MaxBodyChars.Should().Be(100);
        options.ExposeResources.Should().BeTrue();
    }

    [Fact]
    public void 构造_服务集合为null_抛出ArgumentNullException()
    {
        var act = () => ServiceCollectionExtensions.AddSkills(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }
        catch (IOException)
        {
            // 清理失败不影响测试结论。
        }
    }

    private void WriteSkill()
    {
        var directory = Path.Combine(_root, "demo");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "SKILL.md"),
            "---\nname: di-skill\ndescription: 装配用技能\n---\n\n正文");
    }
}
