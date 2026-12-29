namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Sessions;

/// <summary>
/// 验证 token 级上下文预算：估算口径、裁剪行为与两条预算的叠加。
/// </summary>
public sealed class TokenBudgetTests
{
    [Fact]
    public void EstimateText_中文按字计_英文按四字符计一token()
    {
        var estimator = TokenEstimator.Default;

        estimator.EstimateText("你好世界").Should().Be(4);
        estimator.EstimateText("abcd").Should().Be(1);
        estimator.EstimateText("abcde").Should().Be(2);
    }

    [Fact]
    public void EstimateText_混合文本_分别折算后相加()
    {
        var estimator = TokenEstimator.Default;

        // 两个汉字各 1 token，加上 4 个拉丁字符折 1 token。
        estimator.EstimateText("你好abcd").Should().Be(3);
    }

    [Fact]
    public void EstimateText_空文本_返回零()
    {
        TokenEstimator.Default.EstimateText(string.Empty).Should().Be(0);
        TokenEstimator.Default.EstimateText(null).Should().Be(0);
    }

    [Fact]
    public void EstimateMessage_包含工具调用_参数计入占用()
    {
        var estimator = TokenEstimator.Default;

        var withTool = estimator.EstimateMessage(ChatMessage.Assistant(
            "调用工具",
            [new ToolCall { Id = "c1", FunctionName = "read_file", ArgumentsJson = "{\"path\":\"a.txt\"}" }]));

        var plain = estimator.EstimateMessage(ChatMessage.Assistant("调用工具"));

        withTool.Should().BeGreaterThan(plain);
    }

    [Fact]
    public void TrimByTokens_超出预算_丢弃最早的完整回合()
    {
        var messages = new List<ChatMessage>
        {
            ChatMessage.System("系统提示词"),
            ChatMessage.User("第一轮问题，这是一段比较长的中文内容用于估算 token 占用。"),
            ChatMessage.Assistant("第一轮回答，这是一段比较长的中文内容用于估算 token 占用。"),
            ChatMessage.User("第二轮问题，这是一段比较长的中文内容用于估算 token 占用。"),
            ChatMessage.Assistant("第二轮回答，这是一段比较长的中文内容用于估算 token 占用。"),
        };

        var trimmed = ContextTrimmer.TrimByTokens(messages, 40, TokenEstimator.Default);

        trimmed.Should().NotContain(m => m.Content.Contains("第一轮问题"));
        trimmed.Should().Contain(m => m.Content.Contains("第二轮问题"));
        trimmed[0].Content.Should().Be("系统提示词");
    }

    [Fact]
    public void TrimByTokens_未超预算_保持原样()
    {
        var messages = new List<ChatMessage> { ChatMessage.User("简短问题") };

        var trimmed = ContextTrimmer.TrimByTokens(messages, 1000, TokenEstimator.Default);

        trimmed.Should().BeSameAs(messages);
    }

    [Fact]
    public void TrimByTokens_预算为零_不裁剪()
    {
        var messages = new List<ChatMessage> { ChatMessage.User("问题") };

        ContextTrimmer.TrimByTokens(messages, 0, TokenEstimator.Default).Should().BeSameAs(messages);
    }

    [Fact]
    public async Task 配置token预算_长历史被裁剪_模型收到的上下文不超预算()
    {
        var model = new Fakes.ScriptedChatModel();
        for (var i = 0; i < 6; i++)
        {
            model.EnqueueText($"第 {i} 轮回答");
        }

        var options = new AgentOptions { MaxContextTokens = 60 };
        var sessions = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);

        var agent = Fakes.TestAgentFactory.Create(model, Fakes.ToolRegistryBuilder.Build(), options, sessions: sessions);

        for (var i = 0; i < 6; i++)
        {
            await agent.ResumeAsync("session-1", $"第 {i} 轮问题，这是一段用于把上下文撑大的中文内容。");
        }

        var lastRequest = model.Requests[^1];

        // 早期回合已被丢弃：预算只作用在可裁剪的历史上，
        // 系统提示词与当前回合始终保留（与字符预算同一语义）。
        lastRequest.Messages.Should().NotContain(m => m.Content.Contains("第 0 轮问题"));

        var history = lastRequest.Messages.Where(m => m.Role != ChatRole.System).ToArray();
        TokenEstimator.Default.EstimateMessages(history).Should().BeLessThanOrEqualTo(60);
    }

    [Fact]
    public async Task 未配置token预算_上下文不被裁剪()
    {
        var model = new Fakes.ScriptedChatModel();
        for (var i = 0; i < 4; i++)
        {
            model.EnqueueText($"第 {i} 轮回答");
        }

        var agent = Fakes.TestAgentFactory.Create(
            model,
            Fakes.ToolRegistryBuilder.Build(),
            new AgentOptions(),
            sessions: new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null));

        for (var i = 0; i < 4; i++)
        {
            await agent.ResumeAsync("session-1", $"第 {i} 轮问题，这是一段用于把上下文撑大的中文内容。");
        }

        var lastRequest = model.Requests[^1];

        lastRequest.Messages.Should().Contain(m => m.Content.Contains("第 0 轮问题"));
    }
}
