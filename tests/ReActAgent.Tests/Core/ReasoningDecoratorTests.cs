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
            new NativeToolCallStrategy(model, Options.Create(new AgentOptions())));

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
            new NativeToolCallStrategy(model, Options.Create(new AgentOptions())));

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
            new NativeToolCallStrategy(model, Options.Create(new AgentOptions())));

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
            new NativeToolCallStrategy(model, Options.Create(new AgentOptions())),
            model,
            Options.Create(new AgentOptions()));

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
            new NativeToolCallStrategy(model, Options.Create(new AgentOptions())),
            model,
            Options.Create(new AgentOptions()));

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
            new NativeToolCallStrategy(model, Options.Create(new AgentOptions())),
            model,
            Options.Create(new AgentOptions()));

        var step = await strategy.NextStepAsync(new ReasoningContext { Messages = [ChatMessage.User("问题")] });

        step.FinalAnswer.Should().Be("这是答案");
    }

    [Fact]
    public async Task 自检策略_本轮不是最终答案_不触发自检()
    {
        var model = new ScriptedChatModel();
        model.EnqueueToolCall("echo", """{"text":"a"}""", "call_1");

        var strategy = new ReflectionStrategy(
            new NativeToolCallStrategy(model, Options.Create(new AgentOptions())),
            model,
            Options.Create(new AgentOptions()));

        var step = await strategy.NextStepAsync(new ReasoningContext { Messages = [ChatMessage.User("问题")] });

        step.Kind.Should().Be(ReasoningStepKind.Action);
        model.Requests.Should().HaveCount(1);
    }

    [Fact]
    public void 工厂_开启规划与自检_按开关装饰策略()
    {
        var model = new ScriptedChatModel();
        var options = new AgentOptions { EnablePlanning = true, EnableReflection = true };

        var strategy = CreateFactory(model, options).Create(ReActMode.NativeToolCall);

        strategy.Should().BeOfType<ReflectionStrategy>();
    }

    [Fact]
    public void 工厂_关闭开关_返回基础策略()
    {
        var model = new ScriptedChatModel();

        var strategy = CreateFactory(model, new AgentOptions()).Create(ReActMode.NativeToolCall);

        strategy.Should().BeOfType<NativeToolCallStrategy>();
    }

    [Fact]
    public void 工厂_按模式取策略_文本模式取到文本协议策略()
    {
        var model = new ScriptedChatModel();

        var strategy = CreateFactory(model, new AgentOptions()).Create(ReActMode.Textual);

        strategy.Should().BeOfType<TextualReasoningStrategy>();
    }

    [Fact]
    public void 策略_自述模式_原生与文本策略各自声明()
    {
        var model = new ScriptedChatModel();
        var options = Options.Create(new AgentOptions());

        new NativeToolCallStrategy(model, options).Mode.Should().Be(ReActMode.NativeToolCall);
        new TextualReasoningStrategy(model, options).Mode.Should().Be(ReActMode.Textual);
    }

    [Fact]
    public void 工厂_模式没有对应策略_抛出异常()
    {
        var model = new ScriptedChatModel();

        var factory = new ReasoningStrategyFactory(
            [new NativeToolCallStrategy(model, Options.Create(new AgentOptions()))],
            Options.Create(new AgentOptions()),
            model);

        var act = () => factory.Create(ReActMode.Textual);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Textual*");
    }

    [Fact]
    public void 工厂_自动模式_提供方支持原生工具调用时取原生策略()
    {
        var model = new ScriptedChatModel();

        var strategy = CreateFactory(model, new AgentOptions(), new StubModelProvider(true))
            .Create(ReActMode.Auto);

        strategy.Should().BeOfType<NativeToolCallStrategy>();
    }

    [Fact]
    public void 工厂_自动模式_提供方不支持原生工具调用时取文本策略()
    {
        var model = new ScriptedChatModel();

        var strategy = CreateFactory(model, new AgentOptions(), new StubModelProvider(false))
            .Create(ReActMode.Auto);

        strategy.Should().BeOfType<TextualReasoningStrategy>();
    }

    [Fact]
    public void 工厂_自动模式_没有提供方时取文本策略()
    {
        var model = new ScriptedChatModel();

        var strategy = CreateFactory(model, new AgentOptions()).Create(ReActMode.Auto);

        strategy.Should().BeOfType<TextualReasoningStrategy>();
    }

    /// <summary>
    /// 构造只含原生与文本两种基础策略的工厂。
    /// </summary>
    /// <param name="model">模型替身。</param>
    /// <param name="options">运行参数。</param>
    /// <param name="provider">可选的模型提供方；用于自动模式择优。</param>
    /// <returns>策略工厂。</returns>
    private static ReasoningStrategyFactory CreateFactory(
        ScriptedChatModel model,
        AgentOptions options,
        IModelProvider? provider = null)
    {
        var accessor = Options.Create(options);

        return new ReasoningStrategyFactory(
            [
                new NativeToolCallStrategy(model, accessor),
                new TextualReasoningStrategy(model, accessor),
            ],
            accessor,
            model,
            provider);
    }

    /// <summary>
    /// 固定能力声明的模型提供方替身。
    /// </summary>
    private sealed class StubModelProvider : IModelProvider
    {
        private readonly bool _supportsNativeToolCalls;

        /// <summary>
        /// 使用给定的原生工具调用能力初始化提供方。
        /// </summary>
        /// <param name="supportsNativeToolCalls">是否支持原生工具调用。</param>
        public StubModelProvider(bool supportsNativeToolCalls) =>
            _supportsNativeToolCalls = supportsNativeToolCalls;

        /// <inheritdoc/>
        public string Name => "stub";

        /// <inheritdoc/>
        public bool SupportsStreaming => true;

        /// <inheritdoc/>
        public bool SupportsNativeToolCalls => _supportsNativeToolCalls;

        /// <inheritdoc/>
        public IChatModel CreateChatModel(ModelProfile profile) => throw new NotSupportedException();
    }
}
