namespace ReActAgent.Core.Soul;

/// <summary>
/// 读取灵魂文件。
/// </summary>
/// <remarks>
/// <para><b>路径约定：</b>配置项既可以指向具体文件，也可以指向目录——
/// 指向目录时读取该目录下的 <see cref="ManifestFileName"/>。
/// 支持 <c>~</c> 表示用户主目录。</para>
/// <para><b>失败语义：</b>本读取器**不抛异常**：文件缺失、超限或读取失败都通过返回值表达，
/// 由调用方决定回落到哪一份人设。</para>
/// </remarks>
internal static class SoulFileReader
{
    /// <summary>
    /// 灵魂文件在目录下的约定名称。
    /// </summary>
    public const string ManifestFileName = "SOUL.md";

    /// <summary>
    /// 尝试读取灵魂文件。
    /// </summary>
    /// <param name="path">配置的文件或目录路径。</param>
    /// <param name="maxBytes">文件大小上限（字节）。</param>
    /// <param name="content">读取到的文本；失败时为空字符串。</param>
    /// <param name="resolvedPath">解析后的绝对路径；失败时为空字符串。</param>
    /// <param name="error">失败原因；成功时为空字符串。</param>
    /// <returns>读取是否成功。</returns>
    public static bool TryRead(string path, int maxBytes, out string content, out string resolvedPath, out string error)
    {
        content = string.Empty;
        resolvedPath = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(path))
        {
            error = "路径为空。";
            return false;
        }

        var expanded = ExpandHome(path.Trim());
        var full = Path.GetFullPath(expanded);

        try
        {
            if (Directory.Exists(full))
            {
                full = Path.Combine(full, ManifestFileName);
            }

            if (!File.Exists(full))
            {
                error = $"文件不存在：{full}";
                return false;
            }

            var length = new FileInfo(full).Length;

            if (maxBytes > 0 && length > maxBytes)
            {
                error = $"文件大小 {length} 字节超出上限 {maxBytes} 字节。";
                return false;
            }

            content = File.ReadAllText(full);
            resolvedPath = full;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // 读取失败属于配置问题，不应让宿主启动失败：记录原因后回落到默认人设。
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 展开路径中的 <c>~</c> 前缀。
    /// </summary>
    /// <param name="path">原始路径。</param>
    /// <returns>展开后的路径；无法确定用户主目录时原样返回。</returns>
    private static string ExpandHome(string path)
    {
        if (!path.StartsWith('~'))
        {
            return path;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (string.IsNullOrEmpty(home))
        {
            return path;
        }

        return path.Length == 1 ? home : Path.Combine(home, path[2..]);
    }
}
