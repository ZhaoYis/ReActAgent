namespace ReActAgent.Tests.Eval;

using ReActAgent.Eval;

/// <summary>
/// 验证评测骨架自身：数据集读写、打分口径与报告渲染。
/// </summary>
/// <remarks>
/// 评测工具本身出错会让所有评测结论失去意义，因此单独钉住它的行为。
/// </remarks>
public sealed class EvalHarnessTests
{
    [Fact]
    public void Load_合法数据集_按顺序读出用例()
    {
        var path = WriteDataset(
            """{"id":"a","input":"第一个","expectContains":"第一个"}""",
            """{"id":"b","input":"第二个","expectTools":["echo"]}""");

        var cases = EvalDataset.Load(path);

        cases.Should().HaveCount(2);
        cases[0].Id.Should().Be("a");
        cases[1].ExpectTools.Should().ContainSingle().Which.Should().Be("echo");
    }

    [Fact]
    public void Load_某行不是合法JSON_抛出异常并指出行号()
    {
        var path = WriteDataset(
            """{"id":"a","input":"第一个"}""",
            "{ 这不是 JSON");

        var act = () => EvalDataset.Load(path);

        act.Should().Throw<InvalidDataException>().WithMessage("*第 2 行*");
    }

    [Fact]
    public void Load_缺少id_抛出异常()
    {
        var path = WriteDataset("""{"input":"没有标识"}""");

        var act = () => EvalDataset.Load(path);

        act.Should().Throw<InvalidDataException>().WithMessage("*id*");
    }

    [Fact]
    public void Load_文件不存在_抛出异常()
    {
        var act = () => EvalDataset.Load(Path.Combine(Path.GetTempPath(), "不存在的数据集.jsonl"));

        act.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void Save后Load_往返一致()
    {
        var path = Path.Combine(Path.GetTempPath(), $"eval-{Guid.NewGuid():N}.jsonl");

        EvalDataset.Save([new EvalCase { Id = "x", Input = "输入", ExpectContains = "输入" }], path);

        var cases = EvalDataset.Load(path);

        cases.Should().ContainSingle();
        cases[0].Id.Should().Be("x");
        cases[0].ExpectContains.Should().Be("输入");
    }

    [Fact]
    public void Score_全部期望满足_判定通过()
    {
        var evalCase = new EvalCase
        {
            Id = "c",
            Input = "输入",
            ExpectContains = "关键",
            ExpectTools = ["echo"],
        };

        var result = EvalScorer.Score(evalCase, "这是关键结论", ["echo"], null);

        result.Passed.Should().BeTrue();
        result.Failures.Should().BeEmpty();
    }

    [Fact]
    public void Score_工具序列顺序不一致_判定失败()
    {
        var evalCase = new EvalCase { Id = "c", Input = "输入", ExpectTools = ["a", "b"] };

        var result = EvalScorer.Score(evalCase, "答案", ["b", "a"], null);

        result.Passed.Should().BeFalse();
        result.FailureText.Should().Contain("工具调用序列不符");
    }

    [Fact]
    public void Score_答案为空_判定失败()
    {
        var evalCase = new EvalCase { Id = "c", Input = "输入" };

        var result = EvalScorer.Score(evalCase, "  ", [], null);

        result.Passed.Should().BeFalse();
        result.FailureText.Should().Contain("最终答案为空");
    }

    [Fact]
    public void Score_执行异常_判定失败并保留原因()
    {
        var evalCase = new EvalCase { Id = "c", Input = "输入" };

        var result = EvalScorer.Score(evalCase, string.Empty, [], "模型不可用");

        result.Passed.Should().BeFalse();
        result.FailureText.Should().Contain("模型不可用");
    }

    [Fact]
    public void Render_包含通过率与逐条结果()
    {
        var report = new EvalReport(
        [
            EvalScorer.Score(new EvalCase { Id = "ok", Input = "i" }, "答案", [], null),
            EvalScorer.Score(new EvalCase { Id = "bad", Input = "i" }, string.Empty, [], null),
        ]);

        var text = report.Render("测试报告");

        report.Total.Should().Be(2);
        report.Passed.Should().Be(1);
        report.Failed.Should().Be(1);
        text.Should().Contain("测试报告");
        text.Should().Contain("[PASS] ok");
        text.Should().Contain("[FAIL] bad");
    }

    /// <summary>
    /// 把若干行内容写成临时 JSONL 数据集文件。
    /// </summary>
    /// <param name="lines">数据行。</param>
    /// <returns>文件路径；调用方负责清理。</returns>
    private static string WriteDataset(params string[] lines)
    {
        var path = Path.Combine(Path.GetTempPath(), $"eval-{Guid.NewGuid():N}.jsonl");
        File.WriteAllLines(path, lines);

        return path;
    }
}
