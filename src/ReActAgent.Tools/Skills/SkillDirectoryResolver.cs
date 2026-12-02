namespace ReActAgent.Tools.Skills;

/// <summary>
/// 解析配置中的技能扫描目录。
/// </summary>
/// <remarks>
/// <para><b>为什么需要专门解析：</b>配置文件由宿主从应用目录读取，
/// 而配置里的相对路径若只按当前工作目录解析，两者基准不一致：
/// 从别的目录启动就会指向不存在的路径，技能被静默跳过。</para>
/// <para><b>解析顺序：</b></para>
/// <list type="number">
/// <item>绝对路径：直接使用。</item>
/// <item><c>~</c> 开头的路径：展开为用户主目录后按绝对路径处理。</item>
/// <item>其它相对路径：从当前工作目录开始<b>逐级向上</b>查找，
/// 每一级都试一次该相对路径，第一个真实存在的目录胜出；
/// 全部找不到时再尝试应用目录。</item>
/// </list>
/// <para><b>向上查找：</b>与 Git 查找仓库根、包管理器查找依赖目录的做法一致，
/// 让 <c>./samples/skills</c> 这类配置在仓库的任意子目录下都能命中。</para>
/// <para><b>与人设文件解析保持一致：</b><c>ReActAgent.Core</c> 的
/// <c>SoulPathResolver</c> 用同一套规则。两处分属不同实现层无法共享代码，
/// 因此<b>改规则时要同步改另一处</b>；<c>PathResolverConsistencyTests</c> 会守住这条不变量。</para>
/// </remarks>
internal static class SkillDirectoryResolver
{
    /// <summary>
    /// 解析技能目录。
    /// </summary>
    /// <param name="configuredPath">配置中的目录路径。</param>
    /// <param name="resolvedRoot">解析出的实际目录；未解析成功时为 <see langword="null"/>。</param>
    /// <param name="attempts">尝试过的绝对路径，用于告警时说明原因。</param>
    /// <returns>解析出存在的目录返回 <see langword="true"/>。</returns>
    public static bool TryResolve(string configuredPath, out string? resolvedRoot, out IReadOnlyList<string> attempts) =>
        TryResolve(configuredPath, Directory.GetCurrentDirectory(), out resolvedRoot, out attempts);

    /// <summary>
    /// 从指定目录开始解析技能目录。
    /// </summary>
    /// <param name="configuredPath">配置中的目录路径。</param>
    /// <param name="startDirectory">逐级向上查找的起点目录。</param>
    /// <param name="resolvedRoot">解析出的实际目录；未解析成功时为 <see langword="null"/>。</param>
    /// <param name="attempts">尝试过的绝对路径，用于告警时说明原因。</param>
    /// <returns>解析出存在的目录返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 起点目录是显式参数：向上查找是纯函数，测试无需改动进程级的工作目录。
    /// </remarks>
    internal static bool TryResolve(
        string configuredPath,
        string startDirectory,
        out string? resolvedRoot,
        out IReadOnlyList<string> attempts)
    {
        resolvedRoot = null;
        var tried = new List<string>();

        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            attempts = tried;
            return false;
        }

        var expanded = ExpandHome(configuredPath);

        if (Path.IsPathRooted(expanded))
        {
            tried.Add(expanded);

            if (Directory.Exists(expanded))
            {
                resolvedRoot = expanded;
                attempts = tried;
                return true;
            }

            attempts = tried;
            return false;
        }

        foreach (var candidate in EnumerateCandidates(expanded, startDirectory))
        {
            tried.Add(candidate);

            if (Directory.Exists(candidate))
            {
                resolvedRoot = candidate;
                attempts = tried;
                return true;
            }
        }

        attempts = tried;
        return false;
    }

    /// <summary>
    /// 枚举相对路径的候选绝对路径：先从当前工作目录逐级向上，再试应用目录。
    /// </summary>
    /// <param name="relativePath">相对路径。</param>
    /// <param name="startDirectory">起点目录。</param>
    /// <returns>候选绝对路径序列。</returns>
    internal static IEnumerable<string> EnumerateCandidates(string relativePath, string startDirectory)
    {
        var current = new DirectoryInfo(startDirectory);

        while (current is not null)
        {
            yield return Path.GetFullPath(Path.Combine(current.FullName, relativePath));
            current = current.Parent;
        }

        var applicationRoot = AppContext.BaseDirectory;

        if (!string.IsNullOrEmpty(applicationRoot))
        {
            yield return Path.GetFullPath(Path.Combine(applicationRoot, relativePath));
        }
    }

    /// <summary>
    /// 展开路径中的 <c>~</c> 为用户主目录。
    /// </summary>
    /// <param name="path">原始路径。</param>
    /// <returns>展开后的路径。</returns>
    private static string ExpandHome(string path)
    {
        if (path == "~")
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        if (path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, path[2..]);
        }

        return path;
    }
}
