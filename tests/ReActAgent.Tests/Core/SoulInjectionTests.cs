using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Sessions;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证灵魂在系统提示词中的注入行为。
/// </summary>
public sealed class SoulInjectionTests
{
    [Fact]
    public async Task RunAsync_存在灵魂_系统消息以灵魂开头()
    {
        var model = new ScriptedChatModel().EnqueueText("答案");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            souls: new StubSoulProvider(new AgentSoul { Description = "你是「小艺」，你是严谨的助理。" }));

        await agent.RunAsync("问题");

        var system = model.Requests[0].Messages.First(m => m.Role == ChatRole.System);

        system.Content.Should().StartWith("你是「小艺」，你是严谨的助理。");
        system.Content.Should().Contain("你是严谨的助理。");
        system.Content.Should().Contain("工具调用");
    }

    [Fact]
    public async Task RunAsync_自定义系统提示词_灵魂仍然前置()
    {
        var model = new ScriptedChatModel().EnqueueText("答案");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false, SystemPrompt = "自定义的基础提示词。" },
            souls: new StubSoulProvider(new AgentSoul { Description = "你是「小艺」，你是严谨的助理。" }));

        await agent.RunAsync("问题");

        var system = model.Requests[0].Messages.First(m => m.Role == ChatRole.System);

        // 灵魂与基础提示词正交：自定义基础提示词不应让灵魂失效。
        system.Content.Should().StartWith("你是「小艺」，你是严谨的助理。");
        system.Content.Should().EndWith("自定义的基础提示词。");
    }

    [Fact]
    public async Task RunAsync_没有灵魂_系统消息与基础提示词逐字节相同()
    {
        var model = new ScriptedChatModel().EnqueueText("答案");
        var tools = ToolRegistryBuilder.Build(new RecordingTool());
        var agent = TestAgentFactory.Create(
            model,
            tools,
            new AgentOptions { Stream = false });

        await agent.RunAsync("问题");

        var system = model.Requests[0].Messages.First(m => m.Role == ChatRole.System);
        var expected =
            new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall }))
                .BuildSystemPrompt(tools.Definitions);

        system.Content.Should().Be(expected);
    }

    [Fact]
    public async Task RunAsync_灵魂来源返回null_系统消息不含人设()
    {
        var model = new ScriptedChatModel().EnqueueText("答案");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            souls: new StubSoulProvider(null));

        await agent.RunAsync("问题");

        var system = model.Requests[0].Messages.First(m => m.Role == ChatRole.System);

        system.Content.Should().NotContain("你是「");
    }

    [Fact]
    public async Task ResumeAsync_会话已有系统消息_灵魂不重复叠加()
    {
        var store = new InMemorySessionStore(Options.Create(new SessionOptions()), null, null, null);
        var model = new ScriptedChatModel().EnqueueText("答案一").EnqueueText("答案二");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false },
            sessions: store,
            souls: new StubSoulProvider(new AgentSoul { Description = "你是「小艺」。" }));

        await agent.ResumeAsync("s", "问题一");
        await agent.ResumeAsync("s", "问题二");

        var session = await store.GetOrCreateAsync("s");
        var systems = session.Messages.Where(m => m.Role == ChatRole.System).ToList();

        systems.Should().ContainSingle();
        systems[0].Content.Should().Contain("你是「小艺」");
        systems[0].Content.Count(c => c == '「').Should().Be(1);
    }

    /// <summary>
    /// 固定内容的灵魂来源替身。
    /// </summary>
    private sealed class StubSoulProvider : ISoulProvider
    {
        private readonly AgentSoul? _soul;

        public StubSoulProvider(AgentSoul? soul)
        {
            _soul = soul;
        }

        public AgentSoul? Current()
        {
            return _soul;
        }
    }
}
