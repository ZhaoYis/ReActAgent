namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Core.Execution;

/// <summary>
/// 验证只读语句的词法校验。
/// </summary>
public sealed class SqlStatementGuardTests
{
    [Theory]
    [InlineData("SELECT id FROM users")]
    [InlineData("select id from users")]
    [InlineData("WITH t AS (SELECT 1) SELECT * FROM t")]
    [InlineData("SELECT id FROM users -- WHERE id = 1")]
    [InlineData("SELECT id FROM users /* WHERE id = 1 */")]
    public void EnsureReadOnly_只读语句_通过校验(string sql)
    {
        var act = () => SqlStatementGuard.EnsureReadOnly(sql);

        act.Should().NotThrow();
    }

    [Theory]
    [InlineData("INSERT INTO users VALUES (1)")]
    [InlineData("UPDATE users SET name = 'x'")]
    [InlineData("DELETE FROM users")]
    [InlineData("DROP TABLE users")]
    [InlineData("CREATE TABLE t (id int)")]
    [InlineData("EXEC sp_who")]
    [InlineData("GRANT ALL ON users TO bob")]
    public void EnsureReadOnly_写入类语句_被拒绝(string sql)
    {
        var act = () => SqlStatementGuard.EnsureReadOnly(sql);

        act.Should().Throw<ToolExecutionException>();
    }

    [Fact]
    public void EnsureReadOnly_多语句_被拒绝()
    {
        var act = () => SqlStatementGuard.EnsureReadOnly("SELECT 1; DROP TABLE users");

        act.Should().Throw<ToolExecutionException>().WithMessage("*分号*");
    }

    [Fact]
    public void EnsureReadOnly_注释里含写入关键字_通过校验()
    {
        var act = () => SqlStatementGuard.EnsureReadOnly("SELECT id FROM users -- DROP TABLE users");

        act.Should().NotThrow();
    }

    [Fact]
    public void EnsureReadOnly_空语句_被拒绝()
    {
        var act = () => SqlStatementGuard.EnsureReadOnly("   ");

        act.Should().Throw<ToolExecutionException>();
    }

    [Fact]
    public void EnsureReadOnly_含有offset等相似词_不误判()
    {
        var act = () => SqlStatementGuard.EnsureReadOnly("SELECT id FROM users ORDER BY id LIMIT 10 OFFSET 5");

        act.Should().NotThrow();
    }
}
