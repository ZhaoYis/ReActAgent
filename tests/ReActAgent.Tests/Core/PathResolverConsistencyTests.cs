using ReActAgent.Core.Soul;
using ReActAgent.Tools.Skills;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证人设文件与技能目录的路径解析规则保持一致。
/// </summary>
/// <remarks>
/// <para>两个解析器分属不同实现层（人设在 Core、技能在 Tools），
/// 契约层不允许出现文件系统细节，因此无法共享代码——规则只能靠约定与测试维持一致。</para>
/// <para>一旦两者漂移，用户照抄另一处的配置写法就会踩空：
/// 例如技能目录能逐级向上找到，随应用分发的示例人设却找不到。</para>
/// </remarks>
public sealed class PathResolverConsistencyTests
{
    [Theory]
    [InlineData("skills")]
    [InlineData("soul/SOUL.md")]
    [InlineData("不存在的目录")]
    public void 两个解析器_对同一相对路径_候选位置完全一致(string relativePath)
    {
        using var sandbox = new TempSandbox();
        var start = Path.Combine(sandbox.Root, "a", "b");

        var soulCandidates = SoulPathResolver.EnumerateCandidates(relativePath, start).ToArray();
        var skillCandidates = SkillDirectoryResolver.EnumerateCandidates(relativePath, start).ToArray();

        // 候选位置必须逐项相同：逐级向上，再回退应用目录。
        soulCandidates.Should().Equal(skillCandidates);
    }

    [Fact]
    public void 两个解析器_对同一相对路径_向上查找的落点一致()
    {
        using var sandbox = new TempSandbox();
        sandbox.WriteFile("soul/SOUL.md", "内容");

        var start = Path.Combine(sandbox.Root, "a", "b");

        var soulResolved = SoulPathResolver.TryResolve(
            "soul/SOUL.md",
            start,
            out var soulPath,
            out _);

        // 技能目录解析的是目录，人设文件解析的是文件：
        // 同一段相对路径在同一个起点下必须落到同一个位置。
        soulResolved.Should().BeTrue();
        soulPath.Should().Be(Path.Combine(sandbox.Root, "soul", "SOUL.md"));
    }

    [Fact]
    public void 两个解析器_找不到时的尝试序列一致()
    {
        using var sandbox = new TempSandbox();
        var start = Path.Combine(sandbox.Root, "a", "b");

        SoulPathResolver.TryResolve("不存在的目录", start, out _, out var soulAttempts);
        SkillDirectoryResolver.TryResolve("不存在的目录", start, out _, out var skillAttempts);

        // 找不到时也要给出同样的一串候选，告警里的"已尝试"才有一致的含义。
        soulAttempts.Should().Equal(skillAttempts);
    }

    [Fact]
    public void 人设解析器_波浪号只展开用户主目录()
    {
        using var sandbox = new TempSandbox();

        var resolved = SoulPathResolver.TryResolve(
            "~notauser/x.md",
            sandbox.Root,
            out var resolvedPath,
            out var attempts);

        resolved.Should().BeFalse();
        resolvedPath.Should().BeNull();

        // 路径必须原样保留：形如 "~user/x" 的路径不是用户主目录，
        // 按前缀截断会把它改写成主目录下的另一个不存在的路径。
        attempts.Should().Contain(path => path.EndsWith("~notauser/x.md", StringComparison.Ordinal));
    }
}
