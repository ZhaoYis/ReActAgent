using ReActAgent.Tools.Skills;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证从文件系统装载技能包的行为。
/// </summary>
public sealed class FileSystemSkillProviderTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "reactagent-skills",
        Guid.NewGuid().ToString("n"));

    public FileSystemSkillProviderTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void 构造函数_目录含合法技能包_装载出技能()
    {
        WriteSkill("demo", "demo-skill", "演示技能");

        var provider = CreateProvider();

        var skills = provider.List();
        skills.Should().HaveCount(1);
        skills[0].Name.Should().Be("demo-skill");
        skills[0].Description.Should().Be("演示技能");
        skills[0].Body.Should().Contain("正文");
    }

    [Fact]
    public void Find_名称大小写不同_仍能命中()
    {
        WriteSkill("demo", "demo-skill", "演示技能");

        var provider = CreateProvider();

        provider.Find("DEMO-SKILL").Should().NotBeNull();
        provider.Find("demo-skill").Should().NotBeNull();
    }

    [Fact]
    public void Find_技能不存在_返回null而不抛异常()
    {
        WriteSkill("demo", "demo-skill", "演示技能");

        var provider = CreateProvider();

        provider.Find("not-exist").Should().BeNull();
        provider.Find(string.Empty).Should().BeNull();
    }

    [Fact]
    public void 构造函数_子目录缺少清单_该目录被跳过()
    {
        Directory.CreateDirectory(Path.Combine(_root, "no-manifest"));
        WriteSkill("demo", "demo-skill", "演示技能");

        var provider = CreateProvider();

        provider.List().Should().HaveCount(1);
    }

    [Fact]
    public void 构造函数_清单frontmatter非法_该技能被跳过且不影响其它技能()
    {
        Directory.CreateDirectory(Path.Combine(_root, "broken"));
        File.WriteAllText(Path.Combine(_root, "broken", "SKILL.md"), "没有 frontmatter 的文件");
        WriteSkill("demo", "demo-skill", "演示技能");

        var provider = CreateProvider();

        provider.List().Should().HaveCount(1);
        provider.List()[0].Name.Should().Be("demo-skill");
    }

    [Fact]
    public void 构造函数_清单缺少description_该技能被跳过()
    {
        Directory.CreateDirectory(Path.Combine(_root, "no-description"));
        File.WriteAllText(
            Path.Combine(_root, "no-description", "SKILL.md"),
            "---\nname: no-description\n---\n正文");

        var provider = CreateProvider();

        provider.List().Should().BeEmpty();
    }

    [Fact]
    public void 构造函数_技能名重复_保留先出现的并跳过后来者()
    {
        WriteSkill("first", "same-name", "第一个");
        WriteSkill("second", "same-name", "第二个");

        var provider = CreateProvider();

        provider.List().Should().HaveCount(1);
        provider.List()[0].Description.Should().Be("第一个");
    }

    [Fact]
    public void 构造函数_配置白名单_只保留白名单内的技能()
    {
        WriteSkill("a", "skill-a", "A");
        WriteSkill("b", "skill-b", "B");

        var options = new SkillOptions();
        options.Directories.Add(_root);
        options.AllowedSkills.Add("skill-b");

        var provider = new FileSystemSkillProvider(Options.Create(options));

        provider.List().Should().HaveCount(1);
        provider.List()[0].Name.Should().Be("skill-b");
    }

    [Fact]
    public void 构造函数_技能数超过上限_被截断()
    {
        for (var i = 0; i < 5; i++)
        {
            WriteSkill($"skill-{i}", $"skill-{i}", $"技能 {i}");
        }

        var options = new SkillOptions();
        options.Directories.Add(_root);
        options.MaxSkills = 2;

        var provider = new FileSystemSkillProvider(Options.Create(options));

        provider.List().Should().HaveCount(2);
    }

    [Fact]
    public void 构造函数_目录不存在_不抛异常且装载为空()
    {
        var options = new SkillOptions();
        options.Directories.Add(Path.Combine(_root, "not-exist"));

        var provider = new FileSystemSkillProvider(Options.Create(options));

        provider.List().Should().BeEmpty();
    }

    [Fact]
    public void 构造函数_目录项为空_不抛异常()
    {
        var options = new SkillOptions();
        options.Directories.Add("   ");

        var provider = new FileSystemSkillProvider(Options.Create(options));

        provider.List().Should().BeEmpty();
    }

    [Fact]
    public void 构造函数_清单是符号链接_该技能被跳过()
    {
        var outside = Path.Combine(Path.GetTempPath(), $"outside-{Guid.NewGuid():N}.md");
        File.WriteAllText(outside, "---\nname: escaped\ndescription: 越权内容\n---\n机密");

        try
        {
            var directory = Path.Combine(_root, "linked");
            Directory.CreateDirectory(directory);
            File.CreateSymbolicLink(Path.Combine(directory, "SKILL.md"), outside);

            var provider = CreateProvider();

            provider.List().Should().BeEmpty();
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void 构造函数_技能含附带资源_登记相对路径清单()
    {
        WriteSkill("demo", "demo-skill", "演示技能");
        Directory.CreateDirectory(Path.Combine(_root, "demo", "scripts"));
        File.WriteAllText(Path.Combine(_root, "demo", "scripts", "run.sh"), "echo hi");
        File.WriteAllText(Path.Combine(_root, "demo", "notes.md"), "笔记");

        var provider = CreateProvider();

        provider.List()[0].Resources.Should().BeEquivalentTo(["scripts/run.sh", "notes.md"]);
    }

    [Fact]
    public void 构造函数_资源是符号链接_不登记()
    {
        WriteSkill("demo", "demo-skill", "演示技能");
        var outside = Path.Combine(Path.GetTempPath(), $"outside-{Guid.NewGuid():N}.md");
        File.WriteAllText(outside, "机密");

        try
        {
            File.CreateSymbolicLink(Path.Combine(_root, "demo", "link.md"), outside);

            var provider = CreateProvider();

            provider.List()[0].Resources.Should().NotContain("link.md");
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void 构造函数_资源数超过上限_被截断()
    {
        WriteSkill("demo", "demo-skill", "演示技能");

        for (var i = 0; i < 5; i++)
        {
            File.WriteAllText(Path.Combine(_root, "demo", $"file{i}.md"), "内容");
        }

        var options = new SkillOptions();
        options.Directories.Add(_root);
        options.MaxResourcesPerSkill = 2;

        var provider = new FileSystemSkillProvider(Options.Create(options));

        provider.List()[0].Resources.Should().HaveCount(2);
    }

    [Fact]
    public void 构造函数_正文超过上限_被截断并标注原始长度()
    {
        WriteSkill("demo", "demo-skill", "演示技能", body: new string('x', 500));

        var options = new SkillOptions();
        options.Directories.Add(_root);
        options.MaxBodyChars = 100;

        var provider = new FileSystemSkillProvider(Options.Create(options));

        provider.List()[0].Body.Should().Contain("已截断");
        provider.List()[0].Body.Should().Contain("514");
        provider.List()[0].Body.Length.Should().BeLessThan(200);
    }

    [Fact]
    public void 构造函数_选项为null_抛出ArgumentNullException()
    {
        var act = () => new FileSystemSkillProvider(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // 清理失败不影响测试结论。
        }
    }

    private FileSystemSkillProvider CreateProvider()
    {
        var options = new SkillOptions();
        options.Directories.Add(_root);
        return new FileSystemSkillProvider(Options.Create(options));
    }

    private void WriteSkill(string directory, string name, string description, string body = "正文内容")
    {
        var path = Path.Combine(_root, directory);
        Directory.CreateDirectory(path);
        File.WriteAllText(
            Path.Combine(path, "SKILL.md"),
            $"---\nname: {name}\ndescription: {description}\n---\n\n# {name}\n\n{body}");
    }
}
