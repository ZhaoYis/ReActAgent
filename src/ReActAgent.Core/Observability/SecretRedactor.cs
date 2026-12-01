using System.Text.RegularExpressions;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 对轨迹文本做密钥脱敏。
/// </summary>
/// <remarks>
/// <para>轨迹文件会长期留在磁盘上，工具输出与模型回复里出现的凭据
/// 会被原样记录下来，因此写入前必须做一次保守的形态匹配。</para>
/// <para>本实现只做形态匹配，不解析上下文：
/// 宁可漏掉罕见形态，也不能因为过度匹配把正常内容大面积打码。</para>
/// </remarks>
internal static partial class SecretRedactor
{
    /// <summary>
    /// 脱敏后的占位文本。
    /// </summary>
    public const string Placeholder = "***REDACTED***";

    /// <summary>
    /// 把文本中疑似密钥的片段替换为占位文本。
    /// </summary>
    /// <param name="text">原始文本。</param>
    /// <returns>脱敏后的文本。</returns>
    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var result = ApiKeyPattern().Replace(text, Placeholder);
        result = BearerPattern().Replace(result, m => $"{m.Groups["prefix"].Value}{Placeholder}");
        result = KeyValuePattern().Replace(result, m => $"{m.Groups["name"].Value}{Placeholder}");
        return result;
    }

    [GeneratedRegex(@"sk-[A-Za-z0-9_\-]{16,}", RegexOptions.CultureInvariant)]
    private static partial Regex ApiKeyPattern();

    [GeneratedRegex(@"(?<prefix>\b[Bb]earer\s+)[A-Za-z0-9._\-]{8,}", RegexOptions.CultureInvariant)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(
        @"(?<name>\b(?:api[_-]?key|secret|password|passwd|token)\b\s*[:=]\s*)""?[^\s""',;]{6,}",
        RegexOptions.CultureInvariant)]
    private static partial Regex KeyValuePattern();
}
