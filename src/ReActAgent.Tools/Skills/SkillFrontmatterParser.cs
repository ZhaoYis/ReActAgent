using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace ReActAgent.Tools.Skills;

/// <summary>
/// 解析技能包 <c>SKILL.md</c> 的 YAML frontmatter。
/// </summary>
/// <remarks>
/// <para><b>格式：</b>文件以 <c>---</c> 行开头，frontmatter 结束于下一个独立的 <c>---</c> 行，
/// 之后的内容为技能正文。</para>
/// <para><b>失败语义：</b>本解析器**不抛异常**：任何格式问题都返回"无效"结果，
/// 由调用方决定跳过该技能并告警——单个坏文件不应中断整批技能的装载。</para>
/// </remarks>
internal static class SkillFrontmatterParser
{
    private const string Delimiter = "---";

    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .IgnoreUnmatchedProperties()
        .Build();

    /// <summary>
    /// 解析技能文件。
    /// </summary>
    /// <param name="content">文件全文。</param>
    /// <returns>解析结果；文件格式非法时返回 <see cref="SkillParseResult.Invalid"/>。</returns>
    public static SkillParseResult Parse(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return SkillParseResult.Invalid("文件内容为空。");
        }

        var lines = SplitLines(content);
        var start = FindFrontmatterStart(lines);

        if (start < 0)
        {
            return SkillParseResult.Invalid("缺少 frontmatter 起始分隔符 '---'。");
        }

        var end = FindFrontmatterEnd(lines, start + 1);
        if (end < 0)
        {
            return SkillParseResult.Invalid("缺少 frontmatter 结束分隔符 '---'。");
        }

        var yaml = string.Join("\n", lines[(start + 1)..end]);
        var body = string.Join("\n", lines[(end + 1)..]);

        Dictionary<string, object?>? mapping;

        try
        {
            mapping = Deserializer.Deserialize<Dictionary<string, object?>>(yaml);
        }
        catch (YamlException ex)
        {
            return SkillParseResult.Invalid($"frontmatter 不是合法的 YAML：{ex.Message}");
        }

        if (mapping is null)
        {
            return SkillParseResult.Invalid("frontmatter 为空。");
        }

        var name = ReadScalar(mapping, "name");
        var description = ReadScalar(mapping, "description");

        if (string.IsNullOrWhiteSpace(name))
        {
            return SkillParseResult.Invalid("frontmatter 缺少 name。");
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            return SkillParseResult.Invalid("frontmatter 缺少 description。");
        }

        return SkillParseResult.Valid(name.Trim(), description.Trim(), body.Trim());
    }

    /// <summary>
    /// 把文本按行拆开，兼容 LF 与 CRLF 换行。
    /// </summary>
    /// <param name="content">原始文本。</param>
    /// <returns>行数组。</returns>
    private static string[] SplitLines(string content) =>
        content.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

    /// <summary>
    /// 查找 frontmatter 的起始分隔符。
    /// </summary>
    /// <param name="lines">行数组。</param>
    /// <returns>起始行下标；未找到时返回 -1。</returns>
    private static int FindFrontmatterStart(string[] lines)
    {
        // 首行可能带 UTF-8 BOM，解析前先剥掉。
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimStart('﻿').Trim();

            if (line.Length == 0)
            {
                continue;
            }

            return line == Delimiter ? i : -1;
        }

        return -1;
    }

    /// <summary>
    /// 查找 frontmatter 的结束分隔符。
    /// </summary>
    /// <param name="lines">行数组。</param>
    /// <param name="from">起始搜索下标。</param>
    /// <returns>结束行下标；未找到时返回 -1。</returns>
    private static int FindFrontmatterEnd(string[] lines, int from)
    {
        for (var i = from; i < lines.Length; i++)
        {
            if (lines[i].Trim() == Delimiter)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// 从映射中读取一个标量值。
    /// </summary>
    /// <param name="mapping">frontmatter 映射。</param>
    /// <param name="key">键名。</param>
    /// <returns>标量的字符串形式；不存在或不是标量时返回空字符串。</returns>
    private static string ReadScalar(Dictionary<string, object?> mapping, string key)
    {
        if (!mapping.TryGetValue(key, out var value) || value is null)
        {
            return string.Empty;
        }

        // YamlDotNet 会把标量还原为 string / bool / 数字等具体类型，
        // 这里统一转成字符串供上层使用。
        return value as string ?? value.ToString() ?? string.Empty;
    }
}
