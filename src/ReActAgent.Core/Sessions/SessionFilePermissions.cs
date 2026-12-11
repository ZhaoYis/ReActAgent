namespace ReActAgent.Core.Sessions;

/// <summary>
/// 收紧会话文件与目录的访问权限。
/// </summary>
/// <remarks>
/// <para><b>平台差异：</b>Windows 上没有等价的 POSIX 权限位，直接跳过；
/// 依赖操作系统的访问控制列表。</para>
/// </remarks>
internal static class SessionFilePermissions
{
    /// <summary>
    /// 收紧目录权限：仅所有者可读、写与进入。
    /// </summary>
    /// <param name="path">目录路径。</param>
    public static void RestrictDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(
                path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch (IOException)
        {
            // 权限收紧失败不应让存储不可用：文件内容本身仍受沙箱与目录边界保护。
        }
        catch (UnauthorizedAccessException)
        {
            // 同上：不是当前用户创建或无权修改的目录，跳过。
        }
    }

    /// <summary>
    /// 收紧文件权限：仅所有者可读写。
    /// </summary>
    /// <param name="path">文件路径。</param>
    public static void RestrictFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (IOException)
        {
            // 同上：权限收紧是尽力而为，不阻断写入。
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
