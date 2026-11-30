namespace ReActAgent.Tests.Fakes;

/// <summary>
/// 测试期间使用的临时沙箱目录，测试结束后自动清理。
/// </summary>
public sealed class TempSandbox : IDisposable
{
    /// <summary>
    /// 创建临时沙箱目录。
    /// </summary>
    public TempSandbox()
    {
        Root = Path.Combine(Path.GetTempPath(), "reactagent-tests", Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(Root);
    }

    /// <summary>
    /// 获取沙箱根目录的绝对路径。
    /// </summary>
    public string Root { get; }

    /// <summary>
    /// 在沙箱内创建文件并返回其绝对路径。
    /// </summary>
    /// <param name="relativePath">相对于沙箱根目录的路径。</param>
    /// <param name="content">文件内容。</param>
    /// <returns>文件的绝对路径。</returns>
    public string WriteFile(string relativePath, string content)
    {
        var path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>
    /// 清理沙箱目录。
    /// </summary>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch (IOException)
        {
            // 清理失败不影响测试结论。
        }
    }
}
