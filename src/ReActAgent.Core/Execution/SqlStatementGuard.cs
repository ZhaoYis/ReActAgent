using System.Text.RegularExpressions;
using ReActAgent.Abstractions.Exceptions;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 只读语句的词法校验。
/// </summary>
/// <remarks>
/// <para><b>校验规则：</b></para>
/// <list type="number">
/// <item>去掉注释后，语句必须以 <c>SELECT</c> 或 <c>WITH</c> 开头；</item>
/// <item>语句中不允许出现分号（多语句会绕过只读意图）；</item>
/// <item>不允许出现写入类关键字（INSERT、UPDATE、DROP、EXEC 等）。</item>
/// </list>
/// <para><b>能力边界：</b>这是**词法级**校验，无法阻止
/// "SELECT 调函数写库"这类间接写入。因此它只是第一道防线，
/// 真正的保障必须来自数据库侧的只读账号——这一点必须在文档中写明。</para>
/// <para><b>失败语义：</b>校验不通过时抛出 <see cref="ToolExecutionException"/>。</para>
/// <para><b>线程安全：</b>本类型不可变，静态方法无状态。</para>
/// </remarks>
public static class SqlStatementGuard
{
    /// <summary>
    /// 允许作为开头的关键字。
    /// </summary>
    private static readonly string[] AllowedHeads = ["SELECT", "WITH"];

    /// <summary>
    /// 禁止出现的写入类关键字。
    /// </summary>
    private static readonly string[] ForbiddenKeywords =
    [
        "INSERT", "UPDATE", "DELETE", "DROP", "ALTER", "CREATE", "TRUNCATE",
        "GRANT", "REVOKE", "MERGE", "REPLACE", "EXEC", "EXECUTE", "CALL",
        "COPY", "VACUUM", "ATTACH", "DETACH", "PRAGMA", "COMMIT", "ROLLBACK",
        "SAVEPOINT", "LOCK", "RENAME", "REINDEX", "CLUSTER", "ANALYZE",
    ];

    // 词边界匹配：避免把 "OFFSET" 误判成 "SET"、把 "CALLER" 误判成 "CALL"。
    private static readonly Regex ForbiddenPattern = new(
        $@"\b({string.Join('|', ForbiddenKeywords)})\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex LineCommentPattern = new(
        @"--[^\n]*",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex BlockCommentPattern = new(
        @"/\*.*?\*/",
        RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// 校验语句是否为只读查询。
    /// </summary>
    /// <param name="sql">待校验的语句。</param>
    /// <exception cref="ToolExecutionException">语句为空、非只读或包含多语句时抛出。</exception>
    public static void EnsureReadOnly(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            throw new ToolExecutionException("SQL 语句不能为空。");
        }

        var stripped = StripComments(sql);

        if (stripped.Contains(';'))
        {
            throw new ToolExecutionException("只允许单条语句：不接受包含分号的 SQL。");
        }

        var head = ReadHead(stripped);

        if (!AllowedHeads.Contains(head, StringComparer.OrdinalIgnoreCase))
        {
            throw new ToolExecutionException(
                $"只允许 SELECT 或 WITH 开头的只读查询，收到 '{head}'。");
        }

        var forbidden = ForbiddenPattern.Match(stripped);

        if (forbidden.Success)
        {
            throw new ToolExecutionException(
                $"语句中包含不允许的关键字 '{forbidden.Value.ToUpperInvariant()}'，只允许只读查询。");
        }
    }

    /// <summary>
    /// 去掉注释。
    /// </summary>
    /// <param name="sql">原始语句。</param>
    /// <returns>去掉注释后的语句。</returns>
    /// <remarks>
    /// 注释必须先去掉：否则 "-- DROP TABLE" 这类注释会触发误判。
    /// </remarks>
    private static string StripComments(string sql)
    {
        var withoutLine = LineCommentPattern.Replace(sql, " ");
        return BlockCommentPattern.Replace(withoutLine, " ");
    }

    /// <summary>
    /// 读取语句的首个关键字。
    /// </summary>
    /// <param name="sql">语句文本。</param>
    /// <returns>首个关键字；没有字母开头时返回空字符串。</returns>
    private static string ReadHead(string sql)
    {
        var trimmed = sql.TrimStart();
        var end = 0;

        while (end < trimmed.Length && char.IsLetter(trimmed[end]))
        {
            end++;
        }

        return trimmed[..end];
    }
}
