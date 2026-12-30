using ReActAgent.Core.Soul;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证示例人设文件与内置人设保持一致。
/// </summary>
/// <remarks>
/// <para>仓库里的示例人设（<c>samples/soul/SOUL.md</c>）与内置人设
/// （<c>DefaultSoul.DefaultDescription</c>）是同一段文字的两处定义：
/// 示例文件要能被用户直接复制去改，内置人设要保证没有文件时也有稳定的行为风格。</para>
/// <para>两处定义天然会漂移——改了一处忘了另一处，示例与内置就不一致了。
/// 本用例把这条不变量钉住，漂移时立刻失败并给出差异。</para>
/// </remarks>
public sealed class SoulSampleConsistencyTests
{
    [Fact]
    public void 示例人设文件_与内置人设一致()
    {
        var samplePath = Path.Combine(FindRepositoryRoot(), "samples", "soul", "SOUL.md");

        File.Exists(samplePath).Should().BeTrue("示例人设文件应存在：{0}", samplePath);

        var sample = ContentLines(File.ReadAllText(samplePath));
        var builtin = ContentLines(DefaultSoul.DefaultDescription);

        sample.Should().Equal(builtin, "示例人设与内置人设是同一段文字的两处定义，必须同步修改");
    }

    /// <summary>
    /// 取出人设正文中的非空行，忽略示例文件里多出来的空行。
    /// </summary>
    /// <param name="text">人设正文。</param>
    /// <returns>去掉空行后的内容行。</returns>
    private static string[] ContentLines(string text)
    {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToArray();
    }

    /// <summary>
    /// 从测试输出目录逐级向上定位仓库根目录。
    /// </summary>
    /// <returns>仓库根目录的绝对路径。</returns>
    /// <remarks>
    /// 用 <see cref="AppContext.BaseDirectory"/> 而不是当前工作目录：
    /// 工作目录会被其它用例临时改写，不能作为定位依据。
    /// </remarks>
    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);

        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "samples", "soul", "SOUL.md"))
                && Directory.Exists(Path.Combine(current.FullName, "src", "ReActAgent.Core")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("未找到仓库根目录，无法校验示例人设与内置人设是否一致。");
    }
}
