namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Tests.Fakes;
using ReActAgent.Tools;
using ReActAgent.Tools.BuiltIn;

/// <summary>
/// 验证多 Agent 委派与转交：子代理作为工具被调用，转交终止本轮并交给目标代理。
/// </summary>
public sealed class SubAgentTests
{
    [Fact]
    public async Task 委派工具_调用子代理_子代理结论作为观测回喂()
    {
        var subModel = new ScriptedChatModel();
        subModel.EnqueueText("子代理的结论");

        var registry = CreateRegistry("researcher", "负责检索", subModel);

        var tool = new SubAgentTool(registry);

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "delegate_to_agent",
            ArgumentsJson = """{"agent":"researcher","task":"查一下资料"}""",
        });

        result.Content.Should().Be("子代理的结论");
        subModel.Requests.Should().ContainSingle();
        subModel.Requests[0].Messages.Should().Contain(m => m.Content.Contains("查一下资料"));
    }

    [Fact]
    public async Task 委派工具_子代理不存在_转为工具执行异常()
    {
        var registry = CreateRegistry("researcher", "负责检索", new ScriptedChatModel());

        var tool = new SubAgentTool(registry);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "delegate_to_agent",
            ArgumentsJson = """{"agent":"nobody","task":"查一下资料"}""",
        });

        await act.Should().ThrowAsync<ToolExecutionException>().WithMessage("*nobody*");
    }

    [Fact]
    public async Task 委派工具_任务描述为空_转为工具执行异常()
    {
        var registry = CreateRegistry("researcher", "负责检索", new ScriptedChatModel());

        var tool = new SubAgentTool(registry);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "delegate_to_agent",
            ArgumentsJson = """{"agent":"researcher","task":"  "}""",
        });

        await act.Should().ThrowAsync<ToolExecutionException>();
    }

    [Fact]
    public async Task 主代理调用委派工具_子代理结论进入主代理上下文()
    {
        var subModel = new ScriptedChatModel();
        subModel.EnqueueText("子代理的结论");

        var registry = CreateRegistry("researcher", "负责检索", subModel);

        var model = new ScriptedChatModel();
        model.EnqueueToolCall("delegate_to_agent", """{"agent":"researcher","task":"查一下"}""", "call_1");
        model.EnqueueText("已根据子代理的结论回答");

        var tools = ToolRegistryBuilder.Build(new SubAgentTool(registry));
        var agent = TestAgentFactory.Create(
            model,
            tools,
            approvalOptions: new ToolApprovalOptions { RequireApproval = false });

        var result = await agent.RunAsync("去查一下资料");

        result.Content.Should().Be("已根据子代理的结论回答");

        var secondRequest = model.Requests[1];
        var observation = secondRequest.Messages.Should().ContainSingle(m => m.Role == ChatRole.Tool).Subject;
        observation.Content.Should().Be("子代理的结论");
    }

    [Fact]
    public async Task 转交工具_被调用_本轮结束且结果带转交目标()
    {
        var registry = CreateRegistry("specialist", "处理专长问题", new ScriptedChatModel());

        var model = new ScriptedChatModel();
        model.EnqueueToolCall("handoff_to_agent", """{"target":"specialist","message":"请接手"}""", "call_1");

        var tools = ToolRegistryBuilder.Build(new HandoffTool(registry));
        var agent = TestAgentFactory.Create(model, tools);

        var result = await agent.RunAsync("这个该你处理");

        result.HandoffTarget.Should().Be("specialist");
        result.Content.Should().Be("请接手");
        model.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task 转交工具_目标不存在_转为工具执行异常()
    {
        var registry = CreateRegistry("specialist", "处理专长问题", new ScriptedChatModel());

        var tool = new HandoffTool(registry);

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "handoff_to_agent",
            ArgumentsJson = """{"target":"nobody","message":"请接手"}""",
        });

        await act.Should().ThrowAsync<ToolExecutionException>().WithMessage("*nobody*");
    }

    [Fact]
    public void 子代理注册表_名字重复_抛出参数异常()
    {
        var act = () => new SubAgentRegistry(
            new StubServiceProvider(),
            [
                new SubAgentRegistration("a", "说明", _ => CreateStubAgent()),
                new SubAgentRegistration("a", "说明", _ => CreateStubAgent()),
            ]);

        act.Should().Throw<ArgumentException>().WithMessage("*重复*");
    }

    [Fact]
    public void 子代理注册表_解析不存在的名字_抛出工具未找到异常()
    {
        var registry = new SubAgentRegistry(new StubServiceProvider(), []);

        var act = () => registry.Resolve("nobody");

        act.Should().Throw<ToolNotFoundException>();
    }

    [Fact]
    public void 子代理工具注册表_注册委派与转交_主代理可见()
    {
        var registry = CreateRegistry("researcher", "负责检索", new ScriptedChatModel());

        var tools = new SubAgentToolRegistry();
        tools.Register(new SubAgentTool(registry));
        tools.Register(new HandoffTool(registry));

        tools.Definitions.Select(d => d.Function.Name)
            .Should().BeEquivalentTo(["delegate_to_agent", "handoff_to_agent"]);
    }

    /// <summary>
    /// 构造只含一个子代理的注册表。
    /// </summary>
    /// <param name="name">子代理名。</param>
    /// <param name="description">职责说明。</param>
    /// <param name="model">子代理使用的模型替身。</param>
    /// <returns>注册表。</returns>
    private static ISubAgentRegistry CreateRegistry(string name, string description, ScriptedChatModel model)
    {
        var agent = TestAgentFactory.Create(model, ToolRegistryBuilder.Build());

        return new SubAgentRegistry(
            new StubServiceProvider(),
            [new SubAgentRegistration(name, description, agent)]);
    }

    /// <summary>
    /// 构造一个只回答固定文本的子代理。
    /// </summary>
    /// <returns>子代理实例。</returns>
    private static IAgent CreateStubAgent()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("子代理的结论");

        return TestAgentFactory.Create(model, ToolRegistryBuilder.Build());
    }

    /// <summary>
    /// 只提供子代理工厂所需的最小服务提供者。
    /// </summary>
    private sealed class StubServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
