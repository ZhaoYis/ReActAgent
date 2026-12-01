using ReActAgent.Tools.Skills;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证技能扫描目录的解析规则。
/// </summary>
/// <remarks>
/// 解析规则决定了"配置里写了相对路径却扫不到技能"这类问题的成败：
/// 配置文件由宿主从应用目录读取，而相对路径若只按当前工作目录解析，
/// 从仓库的任意子目录启动都会失效。
/// </remarks>
public sealed class SkillDirectoryResolverTests
{
    [Fact]
    public void TryResolve_绝对路径且存在_解析成功()
    {
        var root = CreateTempDirectory();
        try
        {
            var ok = SkillDirectoryResolver.TryResolve(root, out var resolved, out var attempts);

            ok.Should().BeTrue();
            resolved.Should().Be(root);
            attempts.Should().ContainSingle();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryResolve_绝对路径但不存在_解析失败且记录尝试路径()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}");

        var ok = SkillDirectoryResolver.TryResolve(missing, out var resolved, out var attempts);

        ok.Should().BeFalse();
        resolved.Should().BeNull();
        attempts.Should().ContainSingle().Which.Should().Be(missing);
    }

    [Fact]
    public void TryResolve_相对路径且当前工作目录下存在_按当前工作目录解析()
    {
        var root = CreateTempDirectory();
        Directory.CreateDirectory(Path.Combine(root, "child"));
        var original = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(root);
            var ok = SkillDirectoryResolver.TryResolve("./child", out var resolved, out _);

            ok.Should().BeTrue();
            resolved.Should().Be(Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "child")));
        }
        finally
        {
            Directory.SetCurrentDirectory(original);
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryResolve_相对路径在上层目录存在_逐级向上找到它()
    {
        // 构造目录结构：repo/samples/skills，进程工作目录在 repo/src/app 下。
        var repository = CreateTempDirectory();
        Directory.CreateDirectory(Path.Combine(repository, "samples", "skills"));
        var workingDirectory = Path.Combine(repository, "src", "app");
        Directory.CreateDirectory(workingDirectory);

        var original = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var ok = SkillDirectoryResolver.TryResolve("./samples/skills", out var resolved, out var attempts);

            ok.Should().BeTrue();
            resolved.Should().NotBeNull();
            resolved.Should().EndWith(Path.Combine("samples", "skills"));

            // 向上查找：先命中工作目录这一级，再命中它的父级……
            attempts.Should().HaveCountGreaterThan(1);
        }
        finally
        {
            Directory.SetCurrentDirectory(original);
            Directory.Delete(repository, recursive: true);
        }
    }

    [Fact]
    public void TryResolve_相对路径在当前目录存在_优先命中当前目录()
    {
        var root = CreateTempDirectory();
        Directory.CreateDirectory(Path.Combine(root, "skills"));
        var original = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(root);
            var ok = SkillDirectoryResolver.TryResolve("./skills", out var resolved, out var attempts);

            ok.Should().BeTrue();
            resolved.Should().Be(Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "skills")));
            attempts.Should().HaveCount(1);
        }
        finally
        {
            Directory.SetCurrentDirectory(original);
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryResolve_空路径_解析失败()
    {
        SkillDirectoryResolver.TryResolve("   ", out var resolved, out _).Should().BeFalse();
        resolved.Should().BeNull();
    }

    [Fact]
    public void TryResolve_波浪号路径_展开为用户主目录()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var ok = SkillDirectoryResolver.TryResolve("~", out var resolved, out var attempts);

        ok.Should().BeTrue();
        resolved.Should().Be(home);
        attempts.Should().ContainSingle();
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), $"skills-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        return root;
    }
}
