namespace ReActAgent.Tests.OpenTelemetry;

using System.Net;
using System.Text;
using System.Text.Json;
using ReActAgent.Abstractions.Models;
using ReActAgent.OpenTelemetry;
using ReActAgent.Tests.Fakes;

/// <summary>
/// 验证 OTLP 导出：事件映射、批量发送与失败降级。
/// </summary>
public sealed class OtlpTraceSinkTests
{
    [Fact]
    public void Map_工具调用事件_产出合法跨度()
    {
        var mapper = new OtlpEventMapper();

        var span = mapper.Map(new TraceEvent
        {
            Type = TraceEventType.ToolCall,
            Name = "echo",
            Timestamp = DateTimeOffset.UtcNow,
            Iteration = 1,
            ToolCallId = "c1",
        });

        span.TraceId.Should().HaveLength(32);
        span.SpanId.Should().HaveLength(16);
        span.Name.Should().Be("tool.call");
        span.Attributes.Should().Contain(a => a.Key == "name" && a.Value.StringValue == "echo");
        span.Attributes.Should().Contain(a => a.Key == "iteration" && a.Value.IntValue == 1);
        span.Status.Code.Should().Be(1);
    }

    [Fact]
    public void Map_带执行体名称_产出agent_name属性()
    {
        // 多代理的跨度落在同一个后端里，来源名是唯一的区分手段。
        var mapper = new OtlpEventMapper();

        var span = mapper.Map(new TraceEvent
        {
            Type = TraceEventType.ToolCall,
            Name = "echo",
            Timestamp = DateTimeOffset.UtcNow,
            AgentName = "researcher",
        });

        span.Attributes.Should().Contain(a => a.Key == "agent.name" && a.Value.StringValue == "researcher");
    }

    [Fact]
    public void Map_轮次开始_开启新的轨迹并作为父跨度()
    {
        var mapper = new OtlpEventMapper();

        var turn = mapper.Map(new TraceEvent
        {
            Type = TraceEventType.TurnStart,
            Timestamp = DateTimeOffset.UtcNow,
        });

        var tool = mapper.Map(new TraceEvent
        {
            Type = TraceEventType.ToolCall,
            Timestamp = DateTimeOffset.UtcNow,
        });

        tool.TraceId.Should().Be(turn.TraceId);
        tool.ParentSpanId.Should().Be(turn.SpanId);
        turn.ParentSpanId.Should().BeNull();
    }

    [Fact]
    public void Map_下一轮开始_切换到新的轨迹()
    {
        var mapper = new OtlpEventMapper();

        var first = mapper.Map(new TraceEvent { Type = TraceEventType.TurnStart, Timestamp = DateTimeOffset.UtcNow });
        var second = mapper.Map(new TraceEvent { Type = TraceEventType.TurnStart, Timestamp = DateTimeOffset.UtcNow });

        second.TraceId.Should().NotBe(first.TraceId);
    }

    [Fact]
    public void Map_错误事件_状态码为错误并带错误身份()
    {
        var mapper = new OtlpEventMapper();

        var span = mapper.Map(new TraceEvent
        {
            Type = TraceEventType.ToolResult,
            Timestamp = DateTimeOffset.UtcNow,
            IsError = true,
            ErrorName = "tool_failed",
        });

        span.Status.Code.Should().Be(2);
        span.Status.Message.Should().Be("tool_failed");
        span.Attributes.Should().Contain(a => a.Key == "is_error" && a.Value.BoolValue == true);
    }

    [Fact]
    public async Task 攒够一批_自动发送_请求体是OTLP结构()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(handler);

        var options = new OtlpTraceOptions { BatchSize = 2, Endpoint = "http://collector/v1/traces" };

        using var sink = new OtlpTraceSink(client, options, new OtlpEventMapper());

        sink.OnEvent(new TraceEvent { Type = TraceEventType.TurnStart, Timestamp = DateTimeOffset.UtcNow });
        sink.OnEvent(new TraceEvent { Type = TraceEventType.ToolCall, Timestamp = DateTimeOffset.UtcNow });

        await sink.FlushAsync();

        handler.Requests.Should().HaveCount(1);

        var body = handler.RequestBodies[0];
        body.Should().Contain("resourceSpans");
        body.Should().Contain("scopeSpans");
        body.Should().Contain("tool.call");
        body.Should().Contain("service.name");
    }

    [Fact]
    public async Task 手动刷新_把缓冲内容发出()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(handler);

        var options = new OtlpTraceOptions { BatchSize = 100 };

        using var sink = new OtlpTraceSink(client, options, new OtlpEventMapper());

        sink.OnEvent(new TraceEvent { Type = TraceEventType.TurnStart, Timestamp = DateTimeOffset.UtcNow });

        await sink.FlushAsync();

        handler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task 发送失败_不影响流程()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        using var client = new HttpClient(handler);

        var options = new OtlpTraceOptions { BatchSize = 1 };

        using var sink = new OtlpTraceSink(client, options, new OtlpEventMapper());

        sink.OnEvent(new TraceEvent { Type = TraceEventType.TurnStart, Timestamp = DateTimeOffset.UtcNow });

        await sink.FlushAsync();

        // 失败只记日志：调用方不感知异常。
        handler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public void 序列化_时间戳为纳秒字符串()
    {
        var timestamp = DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_123);

        OtlpTimestamp.ToUnixNano(timestamp).Should().Be("1700000000123000000");
    }
}
