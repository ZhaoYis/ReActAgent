using ReActAgent.Abstractions.Exceptions;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 把用户提供的相对路径解析为沙箱内的绝对路径。
/// </summary>
/// <remarks>
/// <para><b>安全约束：</b>必须先把路径规范化（消除 <c>..</c> 与冗余分隔符），
/// 再判断它是否落在沙箱根目录之内；顺序颠倒会让 <c>../</c> 序列逃逸沙箱。</para>
/// <para>符号链接同样需要检查：沙箱内的链接可能指向沙箱外的真实路径。</para>
/// </remarks>
internal sealed class SandboxPathResolver
{
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    private readonly string _root;
    private readonly string _realRoot;

    public SandboxPathResolver(string sandboxRoot)
    {
        if (string.IsNullOrWhiteSpace(sandboxRoot))
        {
            throw new ArgumentException("沙箱根目录不能为空。", nameof(sandboxRoot));
        }

        _root = Path.GetFullPath(sandboxRoot);
        Directory.CreateDirectory(_root);

        // 根目录本身可能位于符号链接之下（例如 macOS 的 /tmp -> /private/tmp），
        // 比较时必须使用同一套解析规则，否则会把合法的沙箱路径误判为越界。
        _realRoot = ResolveRealPath(_root);
    }

    /// <summary>
    /// 获取沙箱根目录的绝对路径。
    /// </summary>
    public string Root => _root;

    /// <summary>
    /// 把相对路径解析为沙箱内的绝对路径。
    /// </summary>
    /// <param name="userPath">用户提供的相对路径。</param>
    /// <returns>位于沙箱内的绝对路径。</returns>
    /// <exception cref="ToolExecutionException">路径为空、为绝对路径或逃逸出沙箱时抛出。</exception>
    public string Resolve(string userPath)
    {
        if (string.IsNullOrWhiteSpace(userPath))
        {
            throw new ToolExecutionException("路径不能为空。");
        }

        if (Path.IsPathRooted(userPath))
        {
            throw new ToolExecutionException(
                $"只允许使用相对于沙箱根目录的路径，收到绝对路径 '{userPath}'。沙箱根目录为 {_root}。");
        }

        var combined = Path.GetFullPath(Path.Combine(_root, userPath));

        if (!IsInsideRoot(combined, _root))
        {
            throw new ToolExecutionException(
                $"路径 '{userPath}' 超出沙箱允许的范围，已被拒绝。沙箱根目录为 {_root}。");
        }

        // 规范化后的路径仍在沙箱内，再检查沿途是否存在指向沙箱外的符号链接。
        var realPath = ResolveRealPath(combined);
        if (!IsInsideRoot(realPath, _realRoot))
        {
            throw new ToolExecutionException(
                $"路径 '{userPath}' 通过符号链接指向沙箱之外，已被拒绝。");
        }

        return combined;
    }

    private static bool IsInsideRoot(string path, string root)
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
    /// <para>这样既能识别"沙箱内的链接指向沙箱外"，又不会因为系统目录本身
    /// （例如 macOS 的 /tmp 是 /private/tmp 的链接）而误判合法路径。</para>
    /// </remarks>
    private static string ResolveRealPath(string path)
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
