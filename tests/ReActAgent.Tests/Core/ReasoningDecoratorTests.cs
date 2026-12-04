namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Reasoning;
using ReActAgent.Tests.Fakes;

/// <summary>
/// 验证规划与自检两个推理策略装饰器。
/// </summary>
public sealed class ReasoningDecoratorTests
{
    [Fact]
    public async Task 规划策略_首轮要求模型先给计划()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("echo", """{"text":"a"}""", "call_1");

        var strategy = new PlanAndExecuteStrategy(
            new NativeToolCallStrategy(model, new AgentOptions()));

        await strategy.NextStepAsync(new ReasoningContext { Messages = [ChatMessage.User("做点事")] });

        // 首轮请求的系统提示词里应带上"先给计划"的要求。
        var request = model.Requests[0];
        request.Messages[0].Content.Should().Contain(PlanAndExecuteStrategy.PlanMarker);
    }

    [Fact]
    public async Task 规划策略_已有计划时_提示已完成步数并要求继续()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("echo", """{"text":"a"}""", "call_1");

        var strategy = new PlanAndExecuteStrategy(
            new NativeToolCallStrategy(model, new AgentOptions()));

        var messages = new List<ChatMessage>
        {
            ChatMessage.User("做点事"),
            ChatMessage.Assistant($"{PlanAndExecuteStrategy.PlanMarker}\n1. 收集资料\n2. 写报告"),
            ChatMessage.Assistant("正在执行第一步", [new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }]),
        };

        await strategy.NextStepAsync(new ReasoningContext { Messages = messages });

        var system = model.Requests[0].Messages[0].Content;

        system.Should().Contain("已完成 1 步");
        system.Should().Contain("请继续执行下一步");
    }

    [Fact]
    public async Task 规划策略_计划全部完成_提示给出最终答案()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("完成");

        var strategy = new PlanAndExecuteStrategy(
            new NativeToolCallStrategy(model, new AgentOptions()));

        var messages = new List<ChatMessage>
        {
            ChatMessage.User("做点事"),
            ChatMessage.Assistant($"{PlanAndExecuteStrategy.PlanMarker}\n1. 收集资料"),
            ChatMessage.Assistant("正在执行第一步", [new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }]),
        };

        await strategy.NextStepAsync(new ReasoningContext { Messages = messages });

        model.Requests[0].Messages[0].Content.Should().Contain("请给出最终答案");
    }

    [Fact]
    public async Task 自检策略_答案无问题_沿用原答案()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("这是答案");
        model.EnqueueText("## 评审\n无\n## 改进答案\n");

        var strategy = new ReflectionStrategy(
            new NativeToolCallStrategy(model, new AgentOptions()),
            model,
            new AgentOptions());

        var step = await strategy.NextStepAsync(new ReasoningContext { Messages = [ChatMessage.User("问题")] });

        step.FinalAnswer.Should().Be("这是答案");
    }

    [Fact]
    public async Task 自检策略_发现改进点_采用改进后的答案()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("这是答案");
        model.EnqueueText("## 评审\n缺少数据来源\n## 改进答案\n这是改进后的答案");

        var strategy = new ReflectionStrategy(
            new NativeToolCallStrategy(model, new AgentOptions()),
            model,
            new AgentOptions());

        var step = await strategy.NextStepAsync(new ReasoningContext { Messages = [ChatMessage.User("问题")] });

        step.FinalAnswer.Should().Be("这是改进后的答案");
    }

    [Fact]
    public async Task 自检策略_自检调用失败_沿用原答案()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("这是答案");
        model.EnqueueException(new InvalidOperationException("模型不可用"));

        var strategy = new ReflectionStrategy(
            new NativeToolCallStrategy(model, new AgentOptions()),
            model,
            new AgentOptions());

        var step = await strategy.NextStepAsync(new ReasoningContext { Messages = [ChatMessage.User("问题")] });

        step.FinalAnswer.Should().Be("这是答案");
    }

    [Fact]
    public async Task 自检策略_本轮不是最终答案_不触发自检()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("echo", """{"text":"a"}""", "call_1");

        var strategy = new ReflectionStrategy(
            new NativeToolCallStrategy(model, new AgentOptions()),
            model,
            new AgentOptions());

        var step = await strategy.NextStepAsync(new ReasoningContext { Messages = [ChatMessage.User("问题")] });

        step.Kind.Should().Be(ReasoningStepKind.Action);
        model.Requests.Should().HaveCount(1);
    }

    [Fact]
    public void 工厂_开启规划与自检_按开关装饰策略()
    {
        var model = new ScriptedChatModel();
        var options = new AgentOptions { EnablePlanning = true, EnableReflection = true };

        var strategy = ReasoningStrategyFactory.Create(ReActMode.NativeToolCall, model, options);

        strategy.Should().BeOfType<ReflectionStrategy>();
    }

    [Fact]
    public void 工厂_关闭开关_返回基础策略()
    {
        var model = new ScriptedChatModel();

        var strategy = ReasoningStrategyFactory.Create(ReActMode.NativeToolCall, model, new AgentOptions());

        strategy.Should().BeOfType<NativeToolCallStrategy>();
    }
}
