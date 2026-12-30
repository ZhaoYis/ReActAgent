namespace ReActAgent.Tests.Core;

using ReActAgent.Core.Sessions;

/// <summary>
/// 验证上下文裁剪的行为与协议安全性。
/// </summary>
public sealed class ContextTrimmerTests
{
    [Fact]
    public void Trim_未超预算_原样返回()
    {
        var messages = new List<ChatMessage>
        {
            ChatMessage.System("系统"),
            ChatMessage.User("你好")
        };

        ContextTrimmer.Trim(messages, 1000).Should().BeSameAs(messages);
    }

    [Fact]
    public void Trim_预算为零_不裁剪()
    {
        var messages = new List<ChatMessage>
        {
            ChatMessage.System("系统"),
            ChatMessage.User(new string('x', 500)),
            ChatMessage.Assistant(new string('y', 500))
        };

        ContextTrimmer.Trim(messages, 0).Should().HaveCount(3);
    }

    [Fact]
    public void Trim_超预算_丢弃最早的完整回合()
    {
        var messages = new List<ChatMessage>
        {
            ChatMessage.System("系统提示词"),
            ChatMessage.User(new string('a', 100)),
            ChatMessage.Assistant(new string('b', 100)),
            ChatMessage.User(new string('c', 100)),
            ChatMessage.Assistant(new string('d', 100))
        };

        var trimmed = ContextTrimmer.Trim(messages, 250);

        trimmed.Should().HaveCount(3);
        trimmed[0].Content.Should().Be("系统提示词");
        trimmed[1].Content.Should().Be(new string('c', 100));
        trimmed[2].Content.Should().Be(new string('d', 100));
    }

    [Fact]
    public void Trim_丢弃回合_不破坏工具调用与结果的配对()
    {
        var messages = new List<ChatMessage>
        {
            ChatMessage.System("系统"),
            ChatMessage.User("第一轮"),
            ChatMessage.Assistant("调用", [new ToolCall { Id = "c1", FunctionName = "calc", ArgumentsJson = "{}" }]),
            ChatMessage.Tool("c1", "结果"),
            ChatMessage.Assistant("完成"),
            ChatMessage.User("第二轮"),
            ChatMessage.Assistant("再调用", [new ToolCall { Id = "c2", FunctionName = "calc", ArgumentsJson = "{}" }]),
            ChatMessage.Tool("c2", "结果2")
        };

        var trimmed = ContextTrimmer.Trim(messages, 120);

        var answered = trimmed
            .Where(m => m.Role == ChatRole.Tool)
            .Select(m => m.ToolCallId)
            .ToHashSet();

        foreach (var message in trimmed.Where(m => m.Role == ChatRole.Assistant))
        {
            foreach (var call in message.ToolCalls)
            {
                answered.Should().Contain(call.Id);
            }
        }
    }

    [Fact]
    public void Trim_丢弃回合_工具调用与工具结果双向配对()
    {
        var messages = new List<ChatMessage>
        {
            ChatMessage.System("系统"),
            ChatMessage.User("第一轮"),
            ChatMessage.Assistant("调用", [new ToolCall { Id = "c1", FunctionName = "calc", ArgumentsJson = "{}" }]),
            ChatMessage.Tool("c1", "结果"),
            ChatMessage.Assistant("完成"),
            ChatMessage.User("第二轮"),
            ChatMessage.Assistant("再调用", [new ToolCall { Id = "c2", FunctionName = "calc", ArgumentsJson = "{}" }]),
            ChatMessage.Tool("c2", "结果2")
        };

        var trimmed = ContextTrimmer.Trim(messages, 120);

        var answered = trimmed
            .Where(m => m.Role == ChatRole.Tool)
            .Select(m => m.ToolCallId)
            .ToHashSet();

        // 方向一：每条工具结果都要有对应的调用请求。
        foreach (var message in trimmed.Where(m => m.Role == ChatRole.Assistant))
        {
            foreach (var call in message.ToolCalls)
            {
                answered.Should().Contain(call.Id);
            }
        }

        // 方向二：每条调用请求都要有对应的工具结果。
        var requested = trimmed
            .Where(m => m.Role == ChatRole.Assistant)
            .SelectMany(m => m.ToolCalls)
            .Select(c => c.Id)
            .ToHashSet();

        foreach (var id in answered)
        {
            requested.Should().Contain(id);
        }
    }

    [Fact]
    public void TrimToCount_超出条数_丢弃的是完整回合()
    {
        var messages = new List<ChatMessage>
        {
            ChatMessage.System("系统"),
            ChatMessage.User("第一轮"),
            ChatMessage.Assistant("调用", [new ToolCall { Id = "c1", FunctionName = "calc", ArgumentsJson = "{}" }]),
            ChatMessage.Tool("c1", "结果"),
            ChatMessage.User("第二轮"),
            ChatMessage.Assistant("回答二")
        };

        var trimmed = ContextTrimmer.TrimToCount(messages, 3);

        // 只剩系统提示词与最后一个回合：第一轮整轮被丢弃，不留半截。
        trimmed.Should().HaveCount(3);
        trimmed[0].Role.Should().Be(ChatRole.System);
        trimmed[1].Content.Should().Be("第二轮");
        trimmed.Should().NotContain(m => m.Role == ChatRole.Tool);
    }

    [Fact]
    public void Trim_系统提示词始终保留()
    {
        var messages = new List<ChatMessage>
        {
            ChatMessage.System(new string('s', 50)),
            ChatMessage.User(new string('u', 500)),
            ChatMessage.Assistant(new string('a', 500))
        };

        var trimmed = ContextTrimmer.Trim(messages, 100);

        trimmed[0].Role.Should().Be(ChatRole.System);
        trimmed[0].Content.Should().Be(new string('s', 50));
    }

    [Fact]
    public void Trim_只保留一个回合时_不裁剪当前回合()
    {
        var messages = new List<ChatMessage>
        {
            ChatMessage.System("系统"),
            ChatMessage.User(new string('u', 500))
        };

        var trimmed = ContextTrimmer.Trim(messages, 10);

        trimmed.Should().HaveCount(2);
    }

    [Fact]
    public void EstimateSize_计入工具调用参数()
    {
        var message = ChatMessage.Assistant("调用",
            [new ToolCall { Id = "c1", FunctionName = "calc", ArgumentsJson = "{\"a\":1}" }]);

        ContextTrimmer.EstimateSize([message]).Should().BeGreaterThan(message.Content.Length);
    }
}
