namespace ReActAgent.Tools.Skills;

/// <summary>
/// 解析配置中的技能扫描目录。
/// </summary>
/// <remarks>
/// <para><b>为什么需要专门解析：</b>配置文件由宿主从应用目录读取，
/// 而配置里的相对路径若只按当前工作目录解析，两者基准不一致：
/// 从仓库的任意子目录启动都会指向不存在的路径，技能被静默跳过。</para>
/// <para><b>解析顺序：</b>绝对路径直接使用；相对路径依次尝试
/// 当前工作目录 → 仓库根目录 → 应用目录，取第一个存在者。</para>
/// <para><b>仓库根目录：</b>从当前工作目录向上查找解决方案文件或 <c>.git</c> 目录，
/// 命中即认为到达仓库根。这让仓库内的示例技能在任何子目录下都可用。</para>
/// </remarks>
internal static class SkillDirectoryResolver
{
    /// <summary>
    /// 用于识别仓库根目录的标记文件或目录。
    /// </summary>
    private static readonly string[] RepositoryMarkers =
    [
        "ReActAgent.slnx",
        "ReActAgent.sln",
        ".git",
    ];

    /// <summary>
    /// 解析技能目录。
    /// </summary>
    /// <param name="configuredPath">配置中的目录路径。</param>
    /// <param name="resolvedRoot">解析出的实际目录；未解析成功时为 <see langword="null"/>。</param>
    /// <param name="attempts">尝试过的绝对路径，用于告警时说明原因。</param>
    /// <returns>解析出存在的目录返回 <see langword="true"/>。</returns>
    public static bool TryResolve(string configuredPath, out string? resolvedRoot, out IReadOnlyList<string> attempts)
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

        foreach (var baseDirectory in CandidateBases())
        {
            var candidate = Path.GetFullPath(Path.Combine(baseDirectory, expanded));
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
    /// 列出相对路径的候选基准目录，按优先级排列。
    /// </summary>
    private static IEnumerable<string> CandidateBases()
    {
        var current = Directory.GetCurrentDirectory();
        yield return current;

        var repositoryRoot = FindRepositoryRoot(current);

        if (repositoryRoot is not null && !string.Equals(repositoryRoot, current, StringComparison.Ordinal))
        {
            yield return repositoryRoot;
        }

        var applicationRoot = AppContext.BaseDirectory;

        if (!string.IsNullOrEmpty(applicationRoot)
            && !string.Equals(applicationRoot, current, StringComparison.Ordinal))
        {
            yield return applicationRoot;
        }
    }

    /// <summary>
    /// 从给定目录向上查找仓库根目录。
    /// </summary>
    /// <param name="startDirectory">起始目录。</param>
    /// <returns>仓库根目录；未找到时返回 <see langword="null"/>。</returns>
    private static string? FindRepositoryRoot(string startDirectory)
    {
        var current = startDirectory;

        while (!string.IsNullOrEmpty(current))
        {
            foreach (var marker in RepositoryMarkers)
            {
                if (File.Exists(Path.Combine(current, marker)) || Directory.Exists(Path.Combine(current, marker)))
                {
                    return current;
                }
            }

            var parent = Path.GetDirectoryName(current);

            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.Ordinal))
            {
                return null;
            }

            current = parent;
        }

        return null;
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
