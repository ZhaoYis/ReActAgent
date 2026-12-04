using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// SQL 查询工具的参数。
/// </summary>
public sealed record SqlQueryParameters
{
    /// <summary>
    /// 获取要执行的查询语句。
    /// </summary>
    [Required]
    [Description("只读 SQL 查询语句，必须以 SELECT 或 WITH 开头，不允许分号")]
    public string Sql { get; init; } = string.Empty;
}

/// <summary>
/// 以只读方式查询数据库的工具。
/// </summary>
/// <remarks>
/// <para><b>作用：</b>让 Agent 用 SQL 取回结构化数据。</para>
/// <para><b>副作用：</b>无（只读）。但查询本身可能很重，
/// 因此由宿主决定连接哪个库、用什么账号。</para>
/// <para><b>权限与路径约束：</b>只接受 <c>SELECT</c> / <c>WITH</c> 开头的单条语句；
/// 写入类关键字一律拒绝。真正的保障来自数据库侧的只读账号。</para>
/// <para><b>失败条件：</b>语句非只读、连接失败或查询出错时抛出
/// <see cref="ToolExecutionException"/>，由执行器转换为错误观测回喂模型。</para>
/// </remarks>
[Tool]
public sealed class SqlQueryTool : ToolBase<SqlQueryParameters>, IToolRiskMetadata
{
    private readonly ISqlQueryExecutor _executor;

    /// <summary>
    /// 使用给定的执行器初始化工具。
    /// </summary>
    /// <param name="executor">只读查询执行器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="executor"/> 为 <see langword="null"/> 时抛出。</exception>
    public SqlQueryTool(ISqlQueryExecutor executor)
    {
        ArgumentNullException.ThrowIfNull(executor);

        _executor = executor;
    }

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "sql_query";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "执行一条只读 SQL 查询并返回结果表格。语句必须以 SELECT 或 WITH 开头、"
        + "不允许分号，也不能包含写入类关键字。请自己写好列名，不要使用 SELECT *。";

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>只读查询不改变数据，恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    /// <remarks>
    /// 声明为只读是必要的：未声明风险等级的工具一律按有副作用处理，
    /// 会被拦在人工确认环节，而只读查询正是最常用的操作。
    /// </remarks>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.ReadOnly;

    /// <summary>
    /// 执行一次只读查询。
    /// </summary>
    /// <param name="parameters">工具参数，包含 SQL 语句。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>格式化后的结果文本。</returns>
    /// <exception cref="ToolExecutionException">语句非只读或查询失败时抛出。</exception>
    protected override async Task<string> ExecuteAsync(SqlQueryParameters parameters, CancellationToken ct)
    {
        var sql = parameters.Sql?.Trim();

        if (string.IsNullOrEmpty(sql))
        {
            throw new ToolExecutionException("SQL 语句不能为空。", null) { ToolName = Name };
        }

        var result = await _executor.ExecuteAsync(sql, ct).ConfigureAwait(false);

        if (result.RowCount == 0)
        {
            return "查询没有返回任何行。";
        }

        return Format(result);
    }

    /// <summary>
    /// 把结果格式化为制表符分隔的文本。
    /// </summary>
    /// <param name="result">查询结果。</param>
    /// <returns>格式化文本。</returns>
    /// <remarks>
    /// 用制表符而不是 Markdown 表格：模型读制表符更稳，
    /// 而竖线在文本内容里可能出现，会破坏表格结构。
    /// </remarks>
    private static string Format(SqlQueryResult result)
    {
        var builder = new StringBuilder();

        builder.AppendLine(string.Join('\t', result.Columns));

        foreach (var row in result.Rows)
        {
            builder.AppendLine(string.Join('\t', row));
        }

        if (result.IsTruncated)
        {
            builder.AppendLine($"（结果已截断，只返回前 {result.RowCount} 行）");
        }

        return builder.ToString().TrimEnd();
    }
}
