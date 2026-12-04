namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 表示一次只读查询的结果。
/// </summary>
public sealed record SqlQueryResult
{
    /// <summary>
    /// 获取结果列名，按查询返回的顺序排列。
    /// </summary>
    public IReadOnlyList<string> Columns { get; init; } = [];

    /// <summary>
    /// 获取结果行；每行与 <see cref="Columns"/> 一一对应。
    /// </summary>
    /// <remarks>
    /// 值以文本承载：不同数据库的类型差异很大，
    /// 交给模型时统一成字符串最省事。
    /// </remarks>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = [];

    /// <summary>
    /// 获取结果是否因超出上限而被截断。
    /// </summary>
    public bool IsTruncated { get; init; }

    /// <summary>
    /// 获取实际返回的行数。
    /// </summary>
    public int RowCount => Rows.Count;
}
