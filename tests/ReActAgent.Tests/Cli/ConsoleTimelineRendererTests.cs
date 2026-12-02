using ReActAgent.Abstractions.Models;
using ReActAgent.Cli;
using ReActAgent.Core.Observability;

namespace ReActAgent.Tests.Cli;

/// <summary>
/// 验证控制台时间轴的渲染结果。
/// </summary>
public sealed class ConsoleTimelineRendererTests
{
    [Fact]
    public void Render_空片段_给出无数据提示()
    {
        var lines = ConsoleTimelineRenderer.Render([]);

        lines.Should().ContainSingle().Which.Should().Contain("没有可展示的时间线");
    }

    [Fact]
    public void Render_模型与工具片段_输出泳道与图例()
    {
        var start = DateTimeOffset.UtcNow;

        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ModelCall,
                Timestamp = start,
                Name = "gpt-test",
                DurationMs = 400,
                TimeToFirstTokenMs = 100,
            },
            new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = start.AddMilliseconds(400),
                Name = "read_file",
                ToolCallId = "call_1",
            },
            new TraceEvent
            {
                Type = TraceEventType.ToolResult,
                Timestamp = start.AddMilliseconds(450),
                Name = "read_file",
                ToolCallId = "call_1",
                Observation = "内容",
                DurationMs = 50,
            },
        ]);

        var lines = ConsoleTimelineRenderer.Render(segments, width: 60);
        var text = string.Join('\n', lines);

        text.Should().Contain("时间轴");
        text.Should().Contain("模型");
        text.Should().Contain("工具");
        text.Should().Contain("#1 模型 gpt-test");
        text.Should().Contain("#2 工具 read_file");
        text.Should().Contain("首字");
    }

    [Fact]
    public void Render_失败的工具_图例标记失败()
    {
        var start = DateTimeOffset.UtcNow;

        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = start,
                Name = "read_file",
                ToolCallId = "call_1",
            },
            new TraceEvent
            {
                Type = TraceEventType.ToolResult,
                Timestamp = start.AddMilliseconds(20),
                Name = "read_file",
                ToolCallId = "call_1",
                Observation = "错误: 文件不存在",
                IsError = true,
                ErrorName = "tool_not_found",
                DurationMs = 20,
            },
        ]);

        var text = string.Join('\n', ConsoleTimelineRenderer.Render(segments, width: 60));

        text.Should().Contain("▒");
    }

    [Fact]
    public void Render_时长未知的片段_图例显示占位而非零()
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

        var text = string.Join('\n', ConsoleTimelineRenderer.Render(segments, width: 60));

        text.Should().Contain("—");
    }

    [Fact]
    public void Render_重叠的工具调用_分行绘制不互相遮挡()
    {
        var start = DateTimeOffset.UtcNow;

        var segments = TrajectoryProjection.Project([
            new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = start,
                Name = "tool_a",
                ToolCallId = "call_1",
            },
            new TraceEvent
            {
                Type = TraceEventType.ToolCall,
                Timestamp = start.AddMilliseconds(10),
                Name = "tool_b",
                ToolCallId = "call_2",
            },
        ]);

        var lines = ConsoleTimelineRenderer.Render(segments, width: 60);
        var toolLines = lines.Count(l => l.Contains("工具 "));

        toolLines.Should().BeGreaterThanOrEqualTo(2);
    }
}
