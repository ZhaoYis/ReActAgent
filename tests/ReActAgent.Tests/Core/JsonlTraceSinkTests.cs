using System.Text.Json;
using ReActAgent.Abstractions.Models;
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
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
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
    public void OnStep与OnEvent_带执行体名称_写入agentName字段()
    {
        // 多代理场景下同一条文件里混有各代理的记录，来源名是唯一的区分手段。
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
            {
                sink.OnStep(new AgentStep
                {
                    Iteration = 0,
                    Phase = AgentStepPhase.Action,
                    ToolName = "web_search",
                    AgentName = "researcher",
                });

                sink.OnEvent(new TraceEvent
                {
                    Type = TraceEventType.ToolCall,
                    Name = "web_search",
                    Timestamp = DateTimeOffset.UtcNow,
                    AgentName = "researcher",
                });
            }

            var lines = File.ReadAllLines(path);
            lines.Should().HaveCount(2);

            foreach (var line in lines)
            {
                using var document = JsonDocument.Parse(line);
                document.RootElement.GetProperty("agentName").GetString().Should().Be("researcher");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OnStep与OnEvent_未归属_不写agentName字段()
    {
        // 空值不写：主代理默认不命名，既有轨迹文件的形态因此不变。
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
            {
                sink.OnStep(new AgentStep { Iteration = 0, Phase = AgentStepPhase.Action, ToolName = "read_file" });
            }

            using var document = JsonDocument.Parse(File.ReadAllLines(path).Single());
            document.RootElement.TryGetProperty("agentName", out _).Should().BeFalse();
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
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path, IncludeContentDeltas = true })))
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
    public void OnContentDelta_默认关闭_不落盘以避免写放大()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
            {
                sink.OnContentDelta("你好");
            }

            // 增量默认关闭：文件不应被创建，写放大从源头避免。
            File.Exists(path).Should().BeFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 写入步骤_行含序号时间戳与类型()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
            {
                sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer, FinalAnswer = "答案" });
                sink.OnStep(new AgentStep { Iteration = 2, Phase = AgentStepPhase.Action, ToolName = "calculator" });
            }

            var lines = File.ReadAllLines(path);

            using var first = JsonDocument.Parse(lines[0]);
            first.RootElement.GetProperty("schemaVersion").GetInt32().Should().Be(JsonlTraceSink.CurrentSchemaVersion);
            first.RootElement.GetProperty("seq").GetInt64().Should().Be(1);
            first.RootElement.GetProperty("type").GetString().Should().Be("step.finalanswer");
            first.RootElement.GetProperty("timestamp").GetDateTimeOffset().Should().NotBe(default);

            using var second = JsonDocument.Parse(lines[1]);
            second.RootElement.GetProperty("seq").GetInt64().Should().Be(2);
            second.RootElement.GetProperty("type").GetString().Should().Be("step.action");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 写入步骤_含耗时与用量字段()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
            {
                sink.OnStep(new AgentStep
                {
                    Iteration = 0,
                    Phase = AgentStepPhase.Observation,
                    ToolName = "read_file",
                    Duration = TimeSpan.FromMilliseconds(12),
                    Usage = new TokenUsage { PromptTokens = 3, CompletionTokens = 4, TotalTokens = 7 },
                });
            }

            using var document = JsonDocument.Parse(File.ReadAllLines(path).Single());
            document.RootElement.GetProperty("durationMs").GetDouble().Should().Be(12);
            document.RootElement.GetProperty("usage").GetProperty("totalTokens").GetInt32().Should().Be(7);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 写入事件_按事件类型落盘()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
            {
                sink.OnEvent(new TraceEvent
                {
                    Type = TraceEventType.ToolResult,
                    Timestamp = DateTimeOffset.UtcNow,
                    Name = "read_file",
                    ToolCallId = "call_1",
                    Observation = "内容",
                    DurationMs = 5,
                });
            }

            using var document = JsonDocument.Parse(File.ReadAllLines(path).Single());
            document.RootElement.GetProperty("type").GetString().Should().Be("tool.result");
            document.RootElement.GetProperty("toolCallId").GetString().Should().Be("call_1");
            document.RootElement.GetProperty("durationMs").GetDouble().Should().Be(5);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 写入摘要事件_类型与摘要正文都进入轨迹文件()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-summary-{Guid.NewGuid():n}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
            {
                sink.OnEvent(new TraceEvent
                {
                    Type = TraceEventType.SessionSummary,
                    Timestamp = DateTimeOffset.UtcNow,
                    Name = "s1",
                    Summary = "摘要正文",
                    EstimatedCost = 0.0123m,
                });
            }

            using var document = JsonDocument.Parse(File.ReadAllLines(path).Single());

            // 事件类型必须可识别：落到 unknown 会让摘要事件在轨迹里无法区分。
            document.RootElement.GetProperty("type").GetString().Should().Be("session.summary");
            document.RootElement.GetProperty("summary").GetString().Should().Be("摘要正文");
            document.RootElement.GetProperty("estimatedCost").GetDecimal().Should().Be(0.0123m);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 写入含疑似密钥的文本_脱敏后落盘()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
            {
                sink.OnStep(new AgentStep
                {
                    Iteration = 0,
                    Phase = AgentStepPhase.Observation,
                    Observation = "使用 " + FakeApiKey + " 完成",
                });
            }

            var content = File.ReadAllText(path);
            content.Should().NotContain(FakeApiKey);
            content.Should().Contain("REDACTED");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 写入超长文本_按上限截断并标注原始长度()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path, MaxEventChars = 50 })))
            {
                sink.OnStep(new AgentStep
                {
                    Iteration = 0,
                    Phase = AgentStepPhase.Observation,
                    Observation = new string('x', 500),
                });
            }

            using var document = JsonDocument.Parse(File.ReadAllLines(path).Single());
            var observation = document.RootElement.GetProperty("observation").GetString()!;
            observation.Length.Should().BeLessThan(120);
            observation.Should().Contain("已截断");
            observation.Should().Contain("500");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 写入含密钥的文本_关闭脱敏时原样落盘()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trace-{Guid.NewGuid():N}.jsonl");

        try
        {
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path, RedactSecrets = false })))
            {
                sink.OnStep(new AgentStep
                {
                    Iteration = 0,
                    Phase = AgentStepPhase.Observation,
                    Observation = "使用 " + FakeApiKey + " 完成",
                });
            }

            File.ReadAllText(path).Should().Contain(FakeApiKey);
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
            using var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path }));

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
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path, IncludeContentDeltas = true })))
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
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
            {
                sink.OnContentDelta(string.Empty);
            }

            File.Exists(path).Should().BeFalse();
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
            var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path }));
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
            using (var sink = new JsonlTraceSink(Options.Create(new TracingOptions { JsonlPath = path })))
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
    public void 路径为空_不产出任何输出也不创建文件()
    {
        // 路径来自配置：未配置时写入器保持空转，不该在启动阶段就抛异常。
        using var sink = new JsonlTraceSink(Options.Create(new TracingOptions()));

        var act = () => sink.OnEvent(new TraceEvent { Type = TraceEventType.TurnStart, Timestamp = DateTimeOffset.UtcNow });

        act.Should().NotThrow();
    }

    /// <summary>
    /// 构造一个形似密钥的测试样本。
    /// </summary>
    /// <remarks>
    /// 样本在运行时拼接，避免把形似密钥的字面量写进仓库触发密钥扫描。
    /// </remarks>
    private static string FakeApiKey => "sk-" + new string('a', 26);
}
