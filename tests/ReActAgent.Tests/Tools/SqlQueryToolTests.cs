namespace ReActAgent.Tests.Tools;

using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tests.Fakes;
using ReActAgent.Tools.BuiltIn;

/// <summary>
/// 验证 SQL 查询工具的结果格式化与执行器交互。
/// </summary>
public sealed class SqlQueryToolTests
{
    [Fact]
    public async Task ExecuteAsync_有结果_返回制表符分隔的表格()
    {
        var executor = new StubSqlExecutor(new SqlQueryResult
        {
            Columns = ["id", "name"],
            Rows = [["1", "张三"], ["2", "李四"]],
        });

        var tool = new SqlQueryTool(executor);

        var result = await tool.ExecuteAsync(Call("SELECT id, name FROM users"));

        result.Content.Should().Contain("id\tname");
        result.Content.Should().Contain("1\t张三");
        executor.LastSql.Should().Be("SELECT id, name FROM users");
    }

    [Fact]
    public async Task ExecuteAsync_没有行_返回明确提示()
    {
        var executor = new StubSqlExecutor(new SqlQueryResult { Columns = ["id"] });

        var tool = new SqlQueryTool(executor);

        var result = await tool.ExecuteAsync(Call("SELECT id FROM users"));

        result.Content.Should().Contain("没有返回任何行");
    }

    [Fact]
    public async Task ExecuteAsync_结果被截断_在输出中标注()
    {
        var executor = new StubSqlExecutor(new SqlQueryResult
        {
            Columns = ["id"],
            Rows = [["1"]],
            IsTruncated = true,
        });

        var tool = new SqlQueryTool(executor);

        var result = await tool.ExecuteAsync(Call("SELECT id FROM users"));

        result.Content.Should().Contain("截断");
    }

    [Fact]
    public async Task ExecuteAsync_语句为空_抛出工具执行异常()
    {
        var executor = new StubSqlExecutor(new SqlQueryResult());
        var tool = new SqlQueryTool(executor);

        var act = async () => await tool.ExecuteAsync(
            new ToolCall { Id = "c1", FunctionName = "sql_query", ArgumentsJson = """{"sql":"  "}""" });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    /// <summary>
    /// 构造一次查询调用。
    /// </summary>
    /// <param name="sql">SQL 文本。</param>
    /// <returns>工具调用。</returns>
    private static ToolCall Call(string sql) => new()
    {
        Id = "c1",
        FunctionName = "sql_query",
        ArgumentsJson = $"{{\"sql\":\"{sql}\"}}",
    };

    /// <summary>
    /// 返回固定结果的执行器替身。
    /// </summary>
    private sealed class StubSqlExecutor : ISqlQueryExecutor
    {
        private readonly SqlQueryResult _result;

        public StubSqlExecutor(SqlQueryResult result)
        {
            _result = result;
        }

        public string? LastSql { get; private set; }

        public Task<SqlQueryResult> ExecuteAsync(string sql, CancellationToken ct = default)
        {
            LastSql = sql;

            return Task.FromResult(_result);
        }
    }
}
