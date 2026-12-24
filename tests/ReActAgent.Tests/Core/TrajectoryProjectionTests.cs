using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证轨迹事件到时间线片段的投影。
/// </summary>
public sealed class TrajectoryProjectionTests
{
    [Fact]
    public void Project_模型调用事件_生成模型片段()
    {
        var start = DateTimeOffset.UtcNow;

        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ModelCall,
                Timestamp = start,
                Name = "gpt-test",
                DurationMs = 500,
                TimeToFirstTokenMs = 120,
            },
        ]);

        var segment = segments.Should().ContainSingle().Subject;
        segment.Kind.Should().Be(TrajectorySegmentKind.Model);
        segment.Index.Should().Be(1);
        segment.Duration.Should().Be(TimeSpan.FromMilliseconds(500));
        segment.TimeToFirstToken.Should().Be(TimeSpan.FromMilliseconds(120));
        segment.CompletedAt.Should().Be(start.AddMilliseconds(500));
    }

    [Fact]
    public void Project_两个执行体用了同一个调用标识_配对不串台()
    {
        // 两个执行体各自可能产生 call_1：只按调用标识配对会交叉配对，
        // 把一个执行体的结果算到另一个头上。
        var start = DateTimeOffset.UtcNow;

        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = start,
                Name = "read_file",
                ToolCallId = "call_1",
                ArgumentsJson = "{}",
                AgentName = "main",
            },
            new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = start.AddMilliseconds(10),
                Name = "web_search",
                ToolCallId = "call_1",
                ArgumentsJson = "{}",
                AgentName = "researcher",
            },
            new TraceEvent
            {
                Type = TraceEventType.ToolResult,
                Timestamp = start.AddMilliseconds(20),
                Name = "read_file",
                ToolCallId = "call_1",
                Observation = "本执行体的内容",
                DurationMs = 20,
                AgentName = "main",
            },
            new TraceEvent
            {
                Type = TraceEventType.ToolResult,
                Timestamp = start.AddMilliseconds(30),
                Name = "web_search",
                ToolCallId = "call_1",
                Observation = "另一执行体的内容",
                DurationMs = 20,
                AgentName = "researcher",
            },
        ]);

        segments.Should().HaveCount(2);

        var main = segments.Single(s => s.AgentName == "main");
        main.Label.Should().Be("read_file");
        main.Detail.Should().Be("本执行体的内容");

        var other = segments.Single(s => s.AgentName == "researcher");
        other.Label.Should().Be("web_search");
        other.Detail.Should().Be("另一执行体的内容");
    }

    [Fact]
    public void Project_片段_携带执行体名称()
    {
        var start = DateTimeOffset.UtcNow;

        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ModelCall,
                Timestamp = start,
                Name = "gpt-test",
                DurationMs = 100,
                AgentName = "researcher",
            },
        ]);

        segments.Should().ContainSingle().Which.AgentName.Should().Be("researcher");
    }

    [Fact]
    public void Project_工具调用与结果_按调用标识合成一个片段()
    {
        var start = DateTimeOffset.UtcNow;

        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = start,
                Name = "read_file",
                ToolCallId = "call_1",
                ArgumentsJson = "{}",
            },
            new TraceEvent
            {
                Type = TraceEventType.ToolResult,
                Timestamp = start.AddMilliseconds(30),
                Name = "read_file",
                ToolCallId = "call_1",
                Observation = "内容",
                DurationMs = 30,
            },
        ]);

        var segment = segments.Should().ContainSingle().Subject;
        segment.Kind.Should().Be(TrajectorySegmentKind.Tool);
        segment.Label.Should().Be("read_file");
        segment.Duration.Should().Be(TimeSpan.FromMilliseconds(30));
        segment.CompletedAt.Should().Be(start.AddMilliseconds(30));
    }

    [Fact]
    public void Project_工具调用缺少结果_保留为进行中片段()
    {
        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = DateTimeOffset.UtcNow,
                Name = "read_file",
                ToolCallId = "call_1",
            },
        ]);

        var segment = segments.Should().ContainSingle().Subject;
        segment.CompletedAt.Should().BeNull();
        segment.Duration.Should().BeNull();
    }

    [Fact]
    public void Project_重试事件_生成重试片段()
    {
        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ModelRetry,
                Timestamp = DateTimeOffset.UtcNow,
                ErrorName = "model_rate_limited",
                DurationMs = 1000,
            },
        ]);

        var segment = segments.Should().ContainSingle().Subject;
        segment.Kind.Should().Be(TrajectorySegmentKind.Retry);
        segment.IsError.Should().BeTrue();
        segment.Duration.Should().Be(TimeSpan.FromMilliseconds(1000));
    }

    [Fact]
    public void Project_多个事件_按开始时刻排序并连续编号()
    {
        var start = DateTimeOffset.UtcNow;

        var segments = TrajectoryProjection.Project([
            new TraceEvent { Type = TraceEventType.ModelCall, Timestamp = start.AddMilliseconds(100) },
            new TraceEvent { Type = TraceEventType.ToolCall, Timestamp = start, Name = "t" },
        ]);

        segments.Should().HaveCount(2);
        segments[0].Kind.Should().Be(TrajectorySegmentKind.Tool);
        segments[0].Index.Should().Be(1);
        segments[1].Kind.Should().Be(TrajectorySegmentKind.Model);
        segments[1].Index.Should().Be(2);
    }

    [Fact]
    public void Project_空事件序列_返回空结果()
    {
        TrajectoryProjection.Project([]).Should().BeEmpty();
    }

    [Fact]
    public void Project_工具调用缺少调用标识_结果作为独立片段保留()
    {
        var start = DateTimeOffset.UtcNow;

        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = start,
                Name = "read_file",
            },
            new TraceEvent
            {
                Type = TraceEventType.ToolResult,
                Timestamp = start.AddMilliseconds(30),
                Name = "read_file",
                Observation = "内容",
            },
        ]);

        // 没有调用标识就无法配对：调用与结果各自成段，信息不丢失。
        segments.Should().HaveCount(2);
        segments.Should().OnlyContain(s => s.Kind == TrajectorySegmentKind.Tool);
    }
}
