namespace ReActAgent.Core.Soul;

/// <summary>
/// 读取人设文件。
/// </summary>
/// <remarks>
/// <para><b>路径约定：</b>配置项既可以指向具体文件，也可以指向目录——
/// 指向目录时读取该目录下的 <c>SOUL.md</c>。相对路径按
/// <see cref="SoulPathResolver"/> 的规则解析（逐级向上 + 应用目录回退）。</para>
/// <para><b>失败语义：</b>本读取器**不抛异常**：文件缺失、超限或读取失败都通过返回值表达，
/// 由调用方决定回落到哪一份人设。</para>
/// </remarks>
internal static class SoulFileReader
{
    /// <summary>
    /// 尝试读取人设文件。
    /// </summary>
    /// <param name="path">配置的文件或目录路径。</param>
    /// <param name="maxBytes">文件大小上限（字节）；小于等于 0 表示不限制。</param>
    /// <returns>读取结果。</returns>
    public static SoulFileReadResult TryRead(string path, int maxBytes)
    {
        if (!SoulPathResolver.TryResolve(path, out var resolvedPath, out var attempts) || resolvedPath is null)
        {
            // 告警必须带上尝试过的绝对路径：只看配置里的相对路径无法判断问题出在哪。
            return SoulFileReadResult.Failure($"文件不存在（已尝试：{string.Join("；", attempts)}）");
        }

        try
        {
            var length = new FileInfo(resolvedPath).Length;

            if (maxBytes > 0 && length > maxBytes)
            {
                return SoulFileReadResult.Failure($"文件大小 {length} 字节超出上限 {maxBytes} 字节。");
            }

            return SoulFileReadResult.Success(File.ReadAllText(resolvedPath), resolvedPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // 读取失败属于配置问题，不应让宿主启动失败：记录原因后回落到默认人设。
            return SoulFileReadResult.Failure(ex.Message);
        }
    }
}
