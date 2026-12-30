using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Reasoning;
using ReActAgent.Tests.Fakes;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证推理策略记录的模型耗时与首字延迟。
/// </summary>
public sealed class ReasoningTimingTests
{
    [Fact]
    public async Task NativeToolCall_流式调用_记录首字延迟与总耗时()
    {
        var model = new ScriptedChatModel().EnqueueChunks(
            new ChatResponseChunk { ContentDelta = "思考" },
            new ChatResponseChunk { ContentDelta = "完毕" });

        var strategy = new NativeToolCallStrategy(model, Options.Create(new AgentOptions { Stream = true }));

        var step = await strategy.NextStepAsync(Context());

        step.TimeToFirstToken.Should().NotBeNull();
        step.Elapsed.Should().NotBeNull();
        step.Elapsed!.Value.Should().BeGreaterThanOrEqualTo(step.TimeToFirstToken!.Value);
    }

    [Fact]
    public async Task NativeToolCall_非流式调用_不虚构首字延迟()
    {
        var model = new ScriptedChatModel().EnqueueText("回答");
        var strategy = new NativeToolCallStrategy(model, Options.Create(new AgentOptions { Stream = false }));

        var step = await strategy.NextStepAsync(Context());

        // 非流式无法拆分等待首字与生成时长，按"不虚构"原则留空。
        step.TimeToFirstToken.Should().BeNull();
        step.Elapsed.Should().NotBeNull();
    }

    [Fact]
    public async Task NativeToolCall_非流式调用_记录模型标识与响应标识()
    {
        var model = new ScriptedChatModel().Enqueue(new ChatResponse
        {
            Content = "回答",
            Model = "gpt-test",
            ResponseId = "resp-1"
        });

        var strategy = new NativeToolCallStrategy(model, Options.Create(new AgentOptions { Stream = false }));

        var step = await strategy.NextStepAsync(Context());

        step.ModelName.Should().Be("gpt-test");
        step.ResponseId.Should().Be("resp-1");
    }

    [Fact]
    public async Task Textual_流式调用_记录首字延迟()
    {
        var model = new ScriptedChatModel().EnqueueChunks(
            new ChatResponseChunk { ContentDelta = "Thought: 好" },
            new ChatResponseChunk { ContentDelta = "\nFinal Answer: 答案" });

        var strategy = new TextualReasoningStrategy(model, Options.Create(new AgentOptions { Stream = true }));

        var step = await strategy.NextStepAsync(Context());

        step.Kind.Should().Be(ReasoningStepKind.FinalAnswer);
        step.TimeToFirstToken.Should().NotBeNull();
        step.Elapsed.Should().NotBeNull();
    }

    [Fact]
    public async Task Textual_非流式调用_不虚构首字延迟()
    {
        var model = new ScriptedChatModel().EnqueueText("Thought: 好\nFinal Answer: 答案");
        var strategy = new TextualReasoningStrategy(model, Options.Create(new AgentOptions { Stream = false }));

        var step = await strategy.NextStepAsync(Context());

        step.TimeToFirstToken.Should().BeNull();
        step.Elapsed.Should().NotBeNull();
    }

    [Fact]
    public async Task Textual_流式调用_用量尾包不含文本_仍能取到用量()
    {
        // OpenAI 协议把用量放在只含 usage 的尾包中，该分片没有文本内容。
        var model = new ScriptedChatModel().EnqueueChunks(
            new ChatResponseChunk { ContentDelta = "Thought: 好" },
            new ChatResponseChunk { ContentDelta = "\nFinal Answer: 答案" },
            new ChatResponseChunk { Usage = new TokenUsage { TotalTokens = 42 } });

        var strategy = new TextualReasoningStrategy(model, Options.Create(new AgentOptions { Stream = true }));

        var step = await strategy.NextStepAsync(Context());

        step.Usage.Should().NotBeNull();
        step.Usage!.TotalTokens.Should().Be(42);
    }

    [Fact]
    public async Task NativeToolCall_流式调用_多次上报用量_取最后一份()
    {
        // 部分服务商会分多次上报用量，只有最后一份才是完整值。
        var model = new ScriptedChatModel().EnqueueChunks(
            new ChatResponseChunk { ContentDelta = "回答", Usage = new TokenUsage { TotalTokens = 10 } },
            new ChatResponseChunk { Usage = new TokenUsage { TotalTokens = 25 } });

        var strategy = new NativeToolCallStrategy(model, Options.Create(new AgentOptions { Stream = true }));

        var step = await strategy.NextStepAsync(Context());

        step.Usage.Should().NotBeNull();
        step.Usage!.TotalTokens.Should().Be(25);
    }

    [Fact]
    public async Task NativeToolCall_模型既无内容也无工具调用_产出Unknown而不是空答案()
    {
        // 空产出不能被当成最终答案：否则 Agent 会静默地以空字符串收敛。
        var model = new ScriptedChatModel().EnqueueText(string.Empty);
        var strategy = new NativeToolCallStrategy(model, Options.Create(new AgentOptions { Stream = false }));

        var step = await strategy.NextStepAsync(Context());

        step.Kind.Should().Be(ReasoningStepKind.Unknown);
        step.FinalAnswer.Should().BeNull();
    }

    [Fact]
    public async Task Textual_模型既无内容也无行动_产出Unknown()
    {
        var model = new ScriptedChatModel().EnqueueText("   ");
        var strategy = new TextualReasoningStrategy(model, Options.Create(new AgentOptions { Stream = false }));

        var step = await strategy.NextStepAsync(Context());

        step.Kind.Should().Be(ReasoningStepKind.Unknown);
    }

    [Fact]
    public async Task 两种模式_模型给出有效内容_都产出最终答案()
    {
        var nativeModel = new ScriptedChatModel().EnqueueText("答案");
        var native = await new NativeToolCallStrategy(nativeModel, Options.Create(new AgentOptions { Stream = false }))
            .NextStepAsync(Context());

        var textualModel = new ScriptedChatModel().EnqueueText("Final Answer: 答案");
        var textual =
            await new TextualReasoningStrategy(textualModel, Options.Create(new AgentOptions { Stream = false }))
                .NextStepAsync(Context());

        native.Kind.Should().Be(ReasoningStepKind.FinalAnswer);
        textual.Kind.Should().Be(ReasoningStepKind.FinalAnswer);
    }

    private static ReasoningContext Context()
    {
        return new ReasoningContext
        {
            Messages = [ChatMessage.User("问题")]
        };
    }
}
