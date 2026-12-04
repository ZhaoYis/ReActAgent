using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象只读 SQL 查询的执行能力。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只执行只读查询并返回结果，
/// 不负责判断语句是否只读——那是实现方的责任，
/// 实现必须在执行前拒绝任何写入语句。</para>
/// <para><b>契约：</b>实现必须以只读方式执行；
/// 查询失败时抛出 <see cref="Exceptions.ToolExecutionException"/> 或
/// <see cref="Exceptions.ReActException"/> 的子类。</para>
/// <para><b>线程安全：</b>实现必须允许并发调用；
/// 连接由实现自行创建与释放。</para>
/// </remarks>
public interface ISqlQueryExecutor
{
    /// <summary>
    /// 执行一次只读查询。
    /// </summary>
    /// <param name="sql">查询语句；必须是只读语句。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>查询结果。</returns>
    Task<SqlQueryResult> ExecuteAsync(string sql, CancellationToken ct = default);
}
