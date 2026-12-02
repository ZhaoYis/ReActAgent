namespace ReActAgent.Core.Soul;

/// <summary>
/// 解析配置中的人设文件路径。
/// </summary>
/// <remarks>
/// <para><b>为什么需要专门解析：</b>配置文件由宿主从应用目录读取，
/// 而配置里的相对路径若只按当前工作目录解析，两者基准不一致：
/// 从别的目录启动就会指向不存在的路径，人设被静默回落成内置的。</para>
/// <para><b>解析顺序：</b></para>
/// <list type="number">
/// <item>绝对路径：直接使用。</item>
/// <item><c>~</c> 开头的路径：展开为用户主目录后按绝对路径处理。</item>
/// <item>其它相对路径：从当前工作目录开始<b>逐级向上</b>查找，
/// 每一级都试一次该相对路径，第一个真实存在的文件胜出；
/// 全部找不到时再尝试应用目录。</item>
/// </list>
/// <para><b>与技能目录保持一致：</b>规则与 <c>ReActAgent.Tools</c> 的技能目录解析相同——
/// 同一份配置里两个相对路径的语义必须一致，否则用户照抄写法就会踩空。
/// 两个实现层不能共享代码（契约层不允许出现文件系统细节），因此规则在此保持同步。</para>
/// </remarks>
internal static class SoulPathResolver
{
    /// <summary>
    /// 人设文件在目录下的约定名称。
    /// </summary>
    public const string ManifestFileName = "SOUL.md";

    /// <summary>
    /// 解析人设文件路径。
    /// </summary>
    /// <param name="configuredPath">配置中的文件或目录路径。</param>
    /// <param name="resolvedPath">解析出的实际文件路径；未解析成功时为 <see langword="null"/>。</param>
    /// <param name="attempts">尝试过的绝对路径，用于告警时说明原因。</param>
    /// <returns>解析出存在的文件返回 <see langword="true"/>。</returns>
    public static bool TryResolve(string configuredPath, out string? resolvedPath, out IReadOnlyList<string> attempts) =>
        TryResolve(configuredPath, Directory.GetCurrentDirectory(), out resolvedPath, out attempts);

    /// <summary>
    /// 从指定目录开始解析人设文件路径。
    /// </summary>
    /// <param name="configuredPath">配置中的文件或目录路径。</param>
    /// <param name="startDirectory">逐级向上查找的起点目录。</param>
    /// <param name="resolvedPath">解析出的实际文件路径；未解析成功时为 <see langword="null"/>。</param>
    /// <param name="attempts">尝试过的绝对路径，用于告警时说明原因。</param>
    /// <returns>解析出存在的文件返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 起点目录是显式参数：向上查找是纯函数，测试无需改动进程级的工作目录。
    /// </remarks>
    internal static bool TryResolve(
        string configuredPath,
        string startDirectory,
        out string? resolvedPath,
        out IReadOnlyList<string> attempts)
    {
        resolvedPath = null;
        var tried = new List<string>();

        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            attempts = tried;
            return false;
        }

        var expanded = ExpandHome(configuredPath.Trim());

        foreach (var candidate in EnumerateCandidates(expanded, startDirectory))
        {
            // 指向目录时按约定读取目录下的 SOUL.md。
            var probe = Directory.Exists(candidate) ? Path.Combine(candidate, ManifestFileName) : candidate;
            tried.Add(probe);

            if (File.Exists(probe))
            {
                resolvedPath = probe;
                attempts = tried;
                return true;
            }
        }

        attempts = tried;
        return false;
    }

    /// <summary>
    /// 枚举相对路径的候选绝对路径：先从起点目录逐级向上，再试应用目录。
    /// </summary>
    /// <param name="path">相对路径。</param>
    /// <param name="startDirectory">起点目录。</param>
    /// <returns>候选绝对路径序列。</returns>
    internal static IEnumerable<string> EnumerateCandidates(string path, string startDirectory)
    {
        if (Path.IsPathRooted(path))
        {
            yield return path;
            yield break;
        }

        var current = new DirectoryInfo(startDirectory);

        while (current is not null)
        {
            yield return Path.Combine(current.FullName, path);
            current = current.Parent;
        }

        var applicationRoot = AppContext.BaseDirectory;

        if (!string.IsNullOrEmpty(applicationRoot))
        {
            yield return Path.Combine(applicationRoot, path);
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

        // 只展开 "~" 与 "~/" 前缀：形如 "~user/x" 的路径不是用户主目录，
        // 按前缀截断会把它变成另一个不存在的路径。
        return path;
    }
}
