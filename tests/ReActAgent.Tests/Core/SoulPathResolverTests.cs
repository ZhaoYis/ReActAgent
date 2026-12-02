using ReActAgent.Core.Soul;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证人设文件路径的解析规则。
/// </summary>
/// <remarks>
/// 相对路径的"逐级向上"是本次修复的核心：从仓库根启动时，
/// 配置里的相对路径必须能命中随应用分发的文件，而不是只按当前工作目录解析。
/// </remarks>
public sealed class SoulPathResolverTests
{
    [Fact]
    public void TryResolve_绝对路径_直接命中()
    {
        using var sandbox = new TempSandbox();
        var path = sandbox.WriteFile("SOUL.md", "内容");

        var resolved = SoulPathResolver.TryResolve(path, out var resolvedPath, out _);

        resolved.Should().BeTrue();
        resolvedPath.Should().Be(path);
    }

    [Fact]
    public void TryResolve_相对路径_从起点目录逐级向上查找()
    {
        using var sandbox = new TempSandbox();
        sandbox.WriteFile("soul/SOUL.md", "内容");

        // 起点在子目录：向上两级后命中。
        var start = Path.Combine(sandbox.Root, "a", "b");

        var resolved = SoulPathResolver.TryResolve(
            "soul/SOUL.md",
            start,
            out var resolvedPath,
            out _);

        resolved.Should().BeTrue();
        resolvedPath.Should().Be(Path.Combine(sandbox.Root, "soul", "SOUL.md"));
    }

    [Fact]
    public void TryResolve_相对路径_起点目录直接命中()
    {
        using var sandbox = new TempSandbox();
        sandbox.WriteFile("SOUL.md", "内容");

        var resolved = SoulPathResolver.TryResolve(
            "SOUL.md",
            sandbox.Root,
            out var resolvedPath,
            out _);

        resolved.Should().BeTrue();
        resolvedPath.Should().Be(Path.Combine(sandbox.Root, "SOUL.md"));
    }

    [Fact]
    public void TryResolve_指向目录_读取目录下的SOUL文件()
    {
        using var sandbox = new TempSandbox();
        sandbox.WriteFile("SOUL.md", "内容");

        var resolved = SoulPathResolver.TryResolve(
            sandbox.Root,
            out var resolvedPath,
            out _);

        resolved.Should().BeTrue();
        resolvedPath.Should().Be(Path.Combine(sandbox.Root, "SOUL.md"));
    }

    [Fact]
    public void TryResolve_文件不存在_返回失败并列出尝试过的路径()
    {
        using var sandbox = new TempSandbox();

        var resolved = SoulPathResolver.TryResolve(
            "缺失/SOUL.md",
            sandbox.Root,
            out var resolvedPath,
            out var attempts);

        resolved.Should().BeFalse();
        resolvedPath.Should().BeNull();
        attempts.Should().NotBeEmpty();

        // 告警必须带上尝试过的路径：只看配置里的相对路径无法判断问题出在哪。
        attempts[0].Should().Be(Path.Combine(sandbox.Root, "缺失", "SOUL.md"));
    }

    [Fact]
    public void TryResolve_路径为空_返回失败()
    {
        var resolved = SoulPathResolver.TryResolve("   ", out _, out var attempts);

        resolved.Should().BeFalse();
        attempts.Should().BeEmpty();
    }

    [Fact]
    public void TryRead_超出大小上限_返回失败并说明原因()
    {
        using var sandbox = new TempSandbox();
        var path = sandbox.WriteFile("SOUL.md", new string('x', 4096));

        var result = SoulFileReader.TryRead(path, 128);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("超出上限");
    }

    [Fact]
    public void TryRead_读取成功_返回内容与绝对路径()
    {
        using var sandbox = new TempSandbox();
        var path = sandbox.WriteFile("SOUL.md", "你是一只住在终端里的猫。");

        var result = SoulFileReader.TryRead(path, 1024);

        result.IsSuccess.Should().BeTrue();
        result.Description.Should().Be("你是一只住在终端里的猫。");
        result.ResolvedPath.Should().Be(path);
    }
}
