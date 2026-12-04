using System.Data;
using System.Data.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 基于 ADO.NET 通用接口的只读查询执行器。
/// </summary>
/// <remarks>
/// <para><b>为什么用 ADO.NET 而不是绑定某个驱动：</b>
/// <c>System.Data.Common</c> 是 BCL 的一部分，宿主提供具体的 <see cref="DbConnection"/>
/// 即可接入任意数据库，仓库因此不需要引入任何驱动包。</para>
/// <para><b>只读保障：</b>执行前做词法校验，并以只读事务执行；
/// 但真正的保障必须来自数据库侧的只读账号——词法校验挡不住间接写入。</para>
/// <para><b>失败语义：</b>连接或查询失败时抛出
/// <see cref="ToolExecutionException"/>，由执行器转换为错误观测回喂模型。</para>
/// <para><b>线程安全：</b>本类无可变状态；每次执行都新建连接，允许并发调用。</para>
/// </remarks>
public sealed class AdoNetSqlQueryExecutor : ISqlQueryExecutor
{
    private readonly Func<DbConnection> _connectionFactory;
    private readonly int _maxRows;
    private readonly TimeSpan _timeout;
    private readonly ILogger _logger;

    /// <summary>
    /// 使用给定的连接工厂初始化执行器。
    /// </summary>
    /// <param name="connectionFactory">创建连接的工厂；每次查询调用一次。</param>
    /// <param name="maxRows">单次查询最多返回多少行。</param>
    /// <param name="timeout">查询超时时长。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="connectionFactory"/> 为 <see langword="null"/> 时抛出。</exception>
    public AdoNetSqlQueryExecutor(
        Func<DbConnection> connectionFactory,
        int maxRows = 200,
        TimeSpan? timeout = null,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);

        _connectionFactory = connectionFactory;
        _maxRows = Math.Max(1, maxRows);
        _timeout = timeout ?? TimeSpan.FromSeconds(30);
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// 执行一条只读查询。
    /// </summary>
    /// <param name="sql">查询语句；必须是只读语句，否则在执行前被拒绝。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>查询结果；超过行数上限时结果被截断。</returns>
    /// <exception cref="Abstractions.Exceptions.ToolExecutionException">
    /// 语句非只读、连接失败或查询出错时抛出。
    /// </exception>
    public async Task<SqlQueryResult> ExecuteAsync(string sql, CancellationToken ct = default)
    {
        SqlStatementGuard.EnsureReadOnly(sql);

        await using var connection = _connectionFactory();

        if (connection is null)
        {
            throw new ToolExecutionException("数据库连接工厂没有返回连接。");
        }

        try
        {
            await connection.OpenAsync(ct).ConfigureAwait(false);

            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = (int)Math.Max(1, _timeout.TotalSeconds);

            await using var transaction = await BeginReadOnlyAsync(connection, ct).ConfigureAwait(false);

            if (transaction is not null)
            {
                command.Transaction = transaction;
            }

            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);

            var columns = new List<string>();

            for (var i = 0; i < reader.FieldCount; i++)
            {
                columns.Add(reader.GetName(i));
            }

            var rows = new List<IReadOnlyList<string>>();
            var truncated = false;

            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                if (rows.Count >= _maxRows)
                {
                    truncated = true;
                    break;
                }

                var row = new string[reader.FieldCount];

                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[i] = await reader.IsDBNullAsync(i, ct).ConfigureAwait(false)
                        ? string.Empty
                        : reader.GetValue(i).ToString() ?? string.Empty;
                }

                rows.Add(row);
            }

            return new SqlQueryResult
            {
                Columns = columns,
                Rows = rows,
                IsTruncated = truncated,
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ToolExecutionException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ToolExecutionException($"查询失败：{ex.Message}", ex);
        }
    }

    /// <summary>
    /// 尝试开启只读查询使用的事务。
    /// </summary>
    /// <param name="connection">数据库连接。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>只读事务；驱动不支持时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 只读事务是纵深防御：词法校验已经拦掉写入语句，
    /// 这里再由数据库保证一次执行期间不会被写入。
    /// </remarks>
    private async Task<DbTransaction?> BeginReadOnlyAsync(DbConnection connection, CancellationToken ct)
    {
        try
        {
            // ADO.NET 没有"只读"这一隔离级别：这里用读已提交，
            // 真正的只读约束来自语句校验与数据库侧的只读账号。
            return await connection
                .BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "驱动不支持只读事务，继续执行（语句已通过只读校验）。");
            return null;
        }
    }
}
