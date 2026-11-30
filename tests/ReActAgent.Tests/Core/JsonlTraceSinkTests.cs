using System.Text.Json;
using ReActAgent.Core.Observability;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证 JSONL 轨迹文件的写入行为。
/// </summary>
public sealed class JsonlTraceSinkTests
{
    [Fact]
    public void OnStep_写入文件_每行一个JSON对象()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(path))
            {
                sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer, FinalAnswer = "答案" });
                sink.OnStep(new AgentStep { Iteration = 2, Phase = AgentStepPhase.Action, ToolName = "calculator" });
            }

            var lines = File.ReadAllLines(path);

            lines.Should().HaveCount(2);
            foreach (var line in lines)
            {
                using var document = JsonDocument.Parse(line);
                document.RootElement.ValueKind.Should().Be(JsonValueKind.Object);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OnContentDelta_写入增量_字段名为delta()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(path))
            {
                sink.OnContentDelta("你好");
            }

            var line = File.ReadAllLines(path).Single();

            using var document = JsonDocument.Parse(line);
            document.RootElement.GetProperty("delta").GetString().Should().Be("你好");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OnStep_写入后立即落盘_不依赖释放即可读到内容()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using var sink = new JsonlTraceSink(path);

            sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer, FinalAnswer = "答案" });

            // 步骤记录必须立即刷新：进程异常终止时也要能看到完整步骤。
            File.ReadAllLines(path).Should().HaveCount(1);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OnContentDelta_写入中文_文件内容保持可读不转义()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(path))
            {
                sink.OnContentDelta("你好");
            }

            // 转义后的 \uXXXX 无法直接阅读，轨迹文件供人工排查，必须保持原文。
            File.ReadAllText(path).Should().Contain("你好");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OnContentDelta_内容为空_不写入文件()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(path))
            {
                sink.OnContentDelta(string.Empty);
            }

            File.ReadAllLines(path).Should().BeEmpty();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Dispose_之后再写入_不抛异常且不追加内容()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            var sink = new JsonlTraceSink(path);
            sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer });
            sink.Dispose();

            var act = () => sink.OnStep(new AgentStep { Iteration = 2, Phase = AgentStepPhase.FinalAnswer });
            act.Should().NotThrow();

            File.ReadAllLines(path).Should().HaveCount(1);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 构造_父目录不存在_自动创建目录并写入文件()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"trace-dir-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "nested", "trace.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(path))
            {
                sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer });
            }

            File.Exists(path).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void 构造_路径为空_抛出ArgumentException()
    {
        var act = () => new JsonlTraceSink("   ");

        act.Should().Throw<ArgumentException>();
    }
}
