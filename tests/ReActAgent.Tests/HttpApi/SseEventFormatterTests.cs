namespace ReActAgent.Tests.HttpApi;

using ReActAgent.Abstractions.Models;
using ReActAgent.HttpApi.Sse;

/// <summary>
/// 验证 SSE 帧的格式与载荷。
/// </summary>
public sealed class SseEventFormatterTests
{
    [Fact]
    public void Format_事件名与数据_组成标准SSE帧()
    {
        var frame = SseEventFormatter.Format("delta", "{\"text\":\"你好\"}");

        frame.Should().Be("event: delta\ndata: {\"text\":\"你好\"}\n\n");
    }

    [Fact]
    public void Delta_内容增量_载荷为text字段()
    {
        var payload = SseEventFormatter.Delta("片段").Data;

        payload.Should().Contain("\"text\":\"片段\"");
        payload.Should().Contain("片段");
    }

    [Fact]
    public void Event_轨迹事件_包含事件类型与名称()
    {
        var payload = SseEventFormatter.Event(new TraceEvent
        {
            Type = TraceEventType.ToolCall,
            Name = "echo",
            Timestamp = DateTimeOffset.UtcNow,
        }).Data;

        payload.Should().Contain("echo");
        payload.Should().Contain("ToolCall");
    }

    [Fact]
    public void Event_轨迹事件_包含执行体名称()
    {
        // 整个事件被序列化，来源名自动随帧下发。
        var payload = SseEventFormatter.Event(new TraceEvent
        {
            Type = TraceEventType.ToolCall,
            Name = "echo",
            Timestamp = DateTimeOffset.UtcNow,
            AgentName = "researcher",
        }).Data;

        payload.Should().Contain("researcher");
        payload.Should().Contain("agentName");
    }

    [Fact]
    public void Done_执行结果_携带状态与答案()
    {
        var payload = SseEventFormatter.Done(new AgentResult { Content = "答案" }).Data;

        payload.Should().Contain("答案");
        payload.Should().Contain("completed");
    }

    [Fact]
    public void ToResponse_挂起结果_状态为suspended并带出问题()
    {
        var response = SseEventFormatter.ToResponse(new AgentResult
        {
            Content = "需要确认",
            State = AgentRunState.Suspended,
            PendingQuestion = "用哪种格式？",
        });

        response.State.Should().Be("suspended");
        response.PendingQuestion.Should().Be("用哪种格式？");
    }
}
