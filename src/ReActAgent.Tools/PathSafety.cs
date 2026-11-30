namespace ReActAgent.Tools;

/// <summary>
/// 路径安全相关的公共逻辑。
/// </summary>
/// <remarks>
/// <para><b>用途：</b>把"路径是否落在允许的根目录内"与"去掉符号链接后的真实路径"
/// 两件事集中在一处，避免每个工具各写一份、各漏一种逃逸方式。</para>
/// <para><b>为什么必须先规范化再判断：</b>路径比较必须在同一套解析规则下进行，
/// 否则系统目录本身是链接（例如 macOS 的 <c>/tmp → /private/tmp</c>）时，
/// 合法的路径会被误判为越界。</para>
/// </remarks>
internal static class PathSafety
{
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    /// <summary>
    /// 判断路径是否位于根目录之内。
    /// </summary>
    /// <param name="path">待判断的绝对路径。</param>
    /// <param name="root">允许的根目录绝对路径。</param>
    /// <returns>位于根目录之内（含根目录自身）返回 <see langword="true"/>。</returns>
    public static bool IsInsideRoot(string path, string root)
    {
        if (string.Equals(path, root, PathComparison))
        {
            return true;
        }

        var prefix = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;

        return path.StartsWith(prefix, PathComparison);
    }

    /// <summary>
    /// 把路径解析为"去掉符号链接"后的真实路径。
    /// </summary>
    /// <param name="path">待解析的绝对路径。</param>
    /// <returns>解析后的真实路径。</returns>
    /// <remarks>
    /// <para>做法是：从最深的、确实存在的祖先目录开始，沿符号链接链向上解析，
    /// 再把尚未存在的部分按原顺序拼回去。</para>
    /// <para>这样既能识别"目录内的链接指向根目录外"，又不会因为系统目录本身
    /// （例如 macOS 的 /tmp 是 /private/tmp 的链接）而误判合法路径。</para>
    /// </remarks>
    public static string ResolveRealPath(string path)
    {
        var pending = new List<string>();
        var current = path;

        while (true)
        {
            FileSystemInfo info = File.Exists(current)
                ? new FileInfo(current)
                : new DirectoryInfo(current);

            if (info.Exists)
            {
                var resolved = ResolveLinkChain(current);

                for (var i = pending.Count - 1; i >= 0; i--)
                {
                    resolved = Path.Combine(resolved, pending[i]);
                }

                return Path.GetFullPath(resolved);
            }

            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.Ordinal))
            {
                return Path.GetFullPath(path);
            }

            pending.Add(Path.GetFileName(current));
            current = parent;
        }
    }

    /// <summary>
    /// 判断路径本身是否为符号链接。
    /// </summary>
    /// <param name="path">待判断的路径。</param>
    /// <returns>是符号链接返回 <see langword="true"/>。</returns>
    public static bool IsSymbolicLink(string path)
    {
        FileSystemInfo info = File.Exists(path)
            ? new FileInfo(path)
            : new DirectoryInfo(path);

        return info.Exists && info.LinkTarget is not null;
    }

    /// <summary>
    /// 沿符号链接链解析路径，直到没有更多链接。
    /// </summary>
    /// <param name="path">起始路径。</param>
    /// <returns>链接链末端的路径。</returns>
    private static string ResolveLinkChain(string path)
    {
        var current = path;

        // 上限用于防御环形符号链接。
        for (var depth = 0; depth < 32; depth++)
        {
            FileSystemInfo info = File.Exists(current)
                ? new FileInfo(current)
                : new DirectoryInfo(current);

            if (!info.Exists)
            {
                break;
            }

            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is null)
            {
                break;
            }

            current = target.FullName;
        }

        return current;
    }
}
