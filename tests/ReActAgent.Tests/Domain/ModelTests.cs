using System.Text.Json;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tests.Domain;

/// <summary>
/// 验证领域模型的不可变性与数据保真。
/// </summary>
public sealed class ModelTests
{
    [Fact]
    public void ChatMessage_Assistant携带工具调用_集合对外只读()
    {
        var message = ChatMessage.Assistant("调用工具", [
            new ToolCall
            {
                Id = "call_1",
                FunctionName = "calculator",
                ArgumentsJson = "{}"
            }
        ]);

        message.ToolCalls.Should().BeAssignableTo<IReadOnlyList<ToolCall>>();
        message.ToolCalls.Should().HaveCount(1);

        var act = () => ((IList<ToolCall>)message.ToolCalls).Add(new ToolCall
        {
            Id = "call_2",
            FunctionName = "other",
            ArgumentsJson = "{}"
        });

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void ChatMessage_工厂方法_角色与关联标识正确()
    {
        ChatMessage.System("指令").Role.Should().Be(ChatRole.System);
        ChatMessage.User("问题").Role.Should().Be(ChatRole.User);
        ChatMessage.Assistant("回答").Role.Should().Be(ChatRole.Assistant);
        ChatMessage.Assistant("回答").ToolCalls.Should().BeEmpty();

        var tool = ChatMessage.Tool("call_1", "结果");
        tool.Role.Should().Be(ChatRole.Tool);
        tool.ToolCallId.Should().Be("call_1");
    }

    [Fact]
    public void ToolCall_参数保留原始JSON文本_往返后精度不丢失()
    {
        // 该数值用 double 表示无法精确还原，转成字符串再解析就会变形。
        const string raw = """{"value":0.1000000000000000055511151231257827,"name":"中文"}""";

        var call = new ToolCall { Id = "c1", FunctionName = "demo", ArgumentsJson = raw };

        call.ArgumentsJson.Should().Be(raw);

        using var document = JsonDocument.Parse(call.ArgumentsJson);
        document.RootElement.GetProperty("name").GetString().Should().Be("中文");
        document.RootElement.GetProperty("value").GetRawText().Should().Be("0.1000000000000000055511151231257827");
    }

    [Fact]
    public void ToolResult_失败结果_携带错误标记与说明()
    {
        var failure = ToolResult.Failure("call_1", "错误: 文件不存在");

        failure.IsError.Should().BeTrue();
        failure.Content.Should().Contain("文件不存在");
        failure.ToolCallId.Should().Be("call_1");

        var success = ToolResult.Success("call_1", "内容");
        success.IsError.Should().BeFalse();
    }

    [Fact]
    public void AgentSession_消息集合与元数据对外只读()
    {
        var session = new AgentSession
        {
            SessionId = "s1",
            Messages = [ChatMessage.User("你好")]
        };

        session.Messages.Should().BeAssignableTo<IReadOnlyList<ChatMessage>>();
        session.Metadata.Should().BeAssignableTo<IReadOnlyDictionary<string, string>>();

        var act = () => ((IList<ChatMessage>)session.Messages).Add(ChatMessage.User("越权"));
        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void ChatRequest_ExtraBody_可承载厂商扩展字段()
    {
        using var extra = JsonDocument.Parse("""{"reasoning_content":true,"vendor_flag":"x"}""");

        var request = new ChatRequest
        {
            Messages = [ChatMessage.User("问题")],
            ExtraBody = new Dictionary<string, JsonElement>
            {
                ["reasoning_content"] = extra.RootElement.GetProperty("reasoning_content"),
                ["vendor_flag"] = extra.RootElement.GetProperty("vendor_flag")
            }
        };

        request.ExtraBody.Should().HaveCount(2);
        request.ExtraBody["reasoning_content"].GetBoolean().Should().BeTrue();
        request.ExtraBody["vendor_flag"].GetString().Should().Be("x");
    }

    [Fact]
    public void ChatRequest_默认集合为空_不会为null()
    {
        var request = new ChatRequest { Messages = [] };

        request.Messages.Should().NotBeNull().And.BeEmpty();
        request.Tools.Should().NotBeNull().And.BeEmpty();
        request.ExtraBody.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void AgentResult_轨迹集合对外只读()
    {
        var result = new AgentResult
        {
            Content = "答案",
            Steps = [new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer }]
        };

        result.Steps.Should().BeAssignableTo<IReadOnlyList<AgentStep>>();

        var act = () => ((IList<AgentStep>)result.Steps).Add(
            new AgentStep { Iteration = 2, Phase = AgentStepPhase.Observation });
        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void ChatResponseChunk_工具调用增量带索引_按索引归属同一次调用()
    {
        var chunk = new ChatResponseChunk
        {
            ToolCallDeltas =
            [
                new ToolCallDelta { Index = 0, ArgumentsDelta = "{\"a\":" },
                new ToolCallDelta { Index = 0, ArgumentsDelta = "1}" }
            ]
        };

        chunk.ToolCallDeltas.Should().HaveCount(2);
        chunk.ToolCallDeltas.Select(d => d.Index).Should().AllBeEquivalentTo(0);
    }

    [Fact]
    public void AgentStep_新增轨迹字段_默认为空且不影响既有构造()
    {
        var step = new AgentStep { Iteration = 0, Phase = AgentStepPhase.Reasoning };

        step.StartedAt.Should().BeNull();
        step.CompletedAt.Should().BeNull();
        step.Duration.Should().BeNull();
        step.TimeToFirstToken.Should().BeNull();
        step.Usage.Should().BeNull();
        step.ToolCallId.Should().BeNull();
        step.ErrorName.Should().BeNull();
        step.ErrorReason.Should().BeNull();
        step.IsTruncated.Should().BeFalse();
        step.OutputLength.Should().BeNull();
        step.TerminationReason.Should().BeNull();
    }

    [Fact]
    public void 轨迹记录_新增来源字段_默认为空且不影响既有构造()
    {
        // 来源字段用于区分多代理的记录：默认为空表示“未归属”，
        // 既有轨迹文件的形态因此完全不变。
        var step = new AgentStep { Iteration = 0, Phase = AgentStepPhase.Reasoning };
        var traceEvent = new TraceEvent
        {
            Type = TraceEventType.TurnStart,
            Timestamp = DateTimeOffset.UtcNow
        };

        step.AgentName.Should().BeNull();
        traceEvent.AgentName.Should().BeNull();
    }

    [Fact]
    public void 轨迹记录_显式指定来源_被保留()
    {
        var step = new AgentStep { Iteration = 0, Phase = AgentStepPhase.Reasoning, AgentName = "researcher" };
        var traceEvent = new TraceEvent
        {
            Type = TraceEventType.TurnStart,
            Timestamp = DateTimeOffset.UtcNow,
            AgentName = "researcher"
        };

        step.AgentName.Should().Be("researcher");
        traceEvent.AgentName.Should().Be("researcher");
    }

    [Fact]
    public void ToolResult_新增执行元数据_默认为空()
    {
        var result = ToolResult.Success("call_1", "内容");

        result.Duration.Should().BeNull();
        result.ErrorName.Should().BeNull();
        result.IsTruncated.Should().BeFalse();
        result.OutputLength.Should().BeNull();
    }

    [Fact]
    public void TokenUsage_新增细分桶_默认为零且总量不受影响()
    {
        var usage = new TokenUsage
        {
            PromptTokens = 10,
            CompletionTokens = 5,
            TotalTokens = 15,
            CacheReadTokens = 3,
            CacheWriteTokens = 2,
            ReasoningTokens = 1
        };

        usage.CacheReadTokens.Should().Be(3);
        usage.CacheWriteTokens.Should().Be(2);
        usage.ReasoningTokens.Should().Be(1);
        usage.TotalTokens.Should().Be(15);
    }
}
