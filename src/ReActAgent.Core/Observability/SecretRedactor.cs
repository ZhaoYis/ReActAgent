using System.Text.RegularExpressions;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 对轨迹文本做密钥脱敏。
/// </summary>
internal static class SecretRedactor
{
    /// <summary>
    /// 脱敏后的占位文本。
    /// </summary>
    public const string Placeholder = "***REDACTED***";

    // 这里刻意不用源生成正则：生成的匹配器会把上百行机器码归到本程序集，
    // 覆盖率统计会被大量永远命不中的生成代码稀释。
    private static readonly Regex ApiKeyPattern = new(
        @"sk-[A-Za-z0-9_\-]{16,}",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex BearerPattern = new(
        @"(?<prefix>\b[Bb]earer\s+)[A-Za-z0-9._\-]{8,}",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex KeyValuePattern = new(
        @"(?<name>\b(?:api[_-]?key|secret|password|passwd|token)\b\s*[:=]\s*)""?[^\s""',;]{6,}",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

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

        var result = ApiKeyPattern.Replace(text, Placeholder);
        result = BearerPattern.Replace(result, m => $"{m.Groups["prefix"].Value}{Placeholder}");
        result = KeyValuePattern.Replace(result, m => $"{m.Groups["name"].Value}{Placeholder}");
        return result;
    }
}
