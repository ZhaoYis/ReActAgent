using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.Skills;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证 load_skill 工具的行为与安全边界。
/// </summary>
public sealed class LoadSkillToolTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "reactagent-loadskill",
        Guid.NewGuid().ToString("n"));

    public LoadSkillToolTests() => Directory.CreateDirectory(_root);

    [Fact]
    public async Task ExecuteAsync_技能存在_返回名称说明与正文()
    {
        WriteSkill();
        var tool = CreateTool();

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"demo-skill"}""",
        });

        result.Content.Should().Contain("# 技能：demo-skill");
        result.Content.Should().Contain("演示技能");
        result.Content.Should().Contain("正文内容");
        result.IsError.Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteAsync_技能名大小写不同_仍能命中()
    {
        WriteSkill();
        var tool = CreateTool();

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"DEMO-SKILL"}""",
        });

        result.Content.Should().Contain("# 技能：demo-skill");
    }

    [Fact]
    public async Task ExecuteAsync_技能不存在_抛出工具执行异常并列出可用技能()
    {
        WriteSkill();
        var tool = CreateTool();

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"not-exist"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("未找到技能");
        exception.Which.Message.Should().Contain("demo-skill");
    }

    [Fact]
    public async Task ExecuteAsync_名称为空_抛出工具执行异常()
    {
        var tool = CreateTool();

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"  "}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_资源开关关闭_拒绝读取资源()
    {
        WriteSkill();
        var tool = CreateTool(exposeResources: false);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"demo-skill","resource":"notes.md"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("关闭状态");
    }

    [Fact]
    public async Task ExecuteAsync_资源开关开启_返回资源内容()
    {
        WriteSkill();
        var tool = CreateTool(exposeResources: true);

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"demo-skill","resource":"notes.md"}""",
        });

        result.Content.Should().Contain("notes.md");
        result.Content.Should().Contain("参考资料内容");
    }

    [Fact]
    public async Task ExecuteAsync_资源路径越界_被拒绝()
    {
        WriteSkill();
        var tool = CreateTool(exposeResources: true);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"demo-skill","resource":"../secret.md"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("超出");
    }

    [Fact]
    public async Task ExecuteAsync_资源路径是绝对路径_被拒绝()
    {
        WriteSkill();
        var tool = CreateTool(exposeResources: true);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"demo-skill","resource":"/etc/passwd"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("绝对路径");
    }

    [Fact]
    public async Task ExecuteAsync_资源不存在_被拒绝并列出可用资源()
    {
        WriteSkill();
        var tool = CreateTool(exposeResources: true);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"demo-skill","resource":"missing.md"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("不存在");
    }

    [Fact]
    public async Task ExecuteAsync_技能无正文_返回占位说明()
    {
        var directory = Path.Combine(_root, "empty-body");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "SKILL.md"),
            "---\nname: empty-body\ndescription: 没有正文\n---\n");

        var options = new SkillOptions();
        options.Directories.Add(_root);
        var tool = new LoadSkillTool(new FileSystemSkillProvider(Options.Create(options)), Options.Create(options));

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "load_skill",
            ArgumentsJson = """{"name":"empty-body"}""",
        });

        result.Content.Should().Contain("没有额外的说明正文");
    }

    [Fact]
    public void 构造_参数为null_抛出ArgumentNullException()
    {
        var skillsAct = () => new LoadSkillTool(null!, Options.Create(new SkillOptions()));
        skillsAct.Should().Throw<ArgumentNullException>();

        var optionsAct = () => new LoadSkillTool(new FileSystemSkillProvider(Options.Create(new SkillOptions())), null!);
        optionsAct.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void 工具名与说明_符合约定()
    {
        var tool = CreateTool();

        tool.Name.Should().Be("load_skill");
        tool.Description.Should().Contain("技能");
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

    [Fact]
    public void 工具声明为临时观测_正文不写入会话历史()
    {
        var tool = CreateTool();

        // 技能正文体积大且只在当前任务里有意义：
        // 写进会话历史会在后续每一轮持续占用上下文。
        tool.Should().BeAssignableTo<ITransientObservationTool>();
        ((ITransientObservationTool)tool).KeepsObservationTransient.Should().BeTrue();
    }

    private LoadSkillTool CreateTool(bool exposeResources = false)
    {
        var options = new SkillOptions { ExposeResources = exposeResources };
        options.Directories.Add(_root);

        return new LoadSkillTool(new FileSystemSkillProvider(Options.Create(options)), Options.Create(options));
    }

    private void WriteSkill()
    {
        var directory = Path.Combine(_root, "demo");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "SKILL.md"),
            "---\nname: demo-skill\ndescription: 演示技能\n---\n\n正文内容");
        File.WriteAllText(Path.Combine(directory, "notes.md"), "参考资料内容");
    }
}
