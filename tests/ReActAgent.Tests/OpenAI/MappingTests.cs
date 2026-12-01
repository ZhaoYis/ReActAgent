using System.Text.Json;
using ReActAgent.OpenAI;
using ReActAgent.OpenAI.Dtos;

namespace ReActAgent.Tests.OpenAI;

public sealed class MappingTests
{
    [Fact]
    public void ToRequest_包含工具_生成tools字段()
    {
        var schema = JsonDocument.Parse("""{"type":"object","properties":{"text":{"type":"string"}}}""").RootElement.Clone();

        var request = new ChatRequest
        {
            Messages = [ChatMessage.User("你好")],
            Tools =
            [
                new ToolDefinition
                {
                    Function = new ToolFunctionDefinition
                    {
                        Name = "echo",
                        Description = "回显",
                        Parameters = schema,
                    },
                },
            ],
        };

        var dto = OpenAiProtocolMapper.ToRequest(request, "gpt-test", new OpenAiOptions());

        dto.Model.Should().Be("gpt-test");
        dto.Tools.Should().HaveCount(1);
        dto.Tools![0].Type.Should().Be("function");
        dto.Tools[0].Function.Name.Should().Be("echo");
        dto.Messages.Should().HaveCount(1);
        dto.Messages[0].Role.Should().Be("user");
    }

    [Fact]
    public void ToRequest_没有工具_不生成tools字段()
    {
        var request = new ChatRequest { Messages = [ChatMessage.User("你好")] };

        var dto = OpenAiProtocolMapper.ToRequest(request, "gpt-test", new OpenAiOptions());

        dto.Tools.Should().BeNull();
    }

    [Fact]
    public void ToRequest_助手消息带工具调用_内容为null且携带tool_calls()
    {
        var request = new ChatRequest
        {
            Messages =
            [
                ChatMessage.Assistant(string.Empty,
                [
                    new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = """{"a":1}""" },
                ]),
            ],
        };

        var dto = OpenAiProtocolMapper.ToRequest(request, "gpt-test", new OpenAiOptions());

        dto.Messages[0].Content.Should().BeNull();
        dto.Messages[0].ToolCalls.Should().HaveCount(1);
        dto.Messages[0].ToolCalls![0].Function.Arguments.Should().Be("""{"a":1}""");
    }

    [Fact]
    public void ToRequest_工具消息_携带tool_call_id()
    {
        var request = new ChatRequest { Messages = [ChatMessage.Tool("c1", "结果")] };

        var dto = OpenAiProtocolMapper.ToRequest(request, "gpt-test", new OpenAiOptions());

        dto.Messages[0].Role.Should().Be("tool");
        dto.Messages[0].ToolCallId.Should().Be("c1");
    }

    [Fact]
    public void ToResponse_完整响应_映射为领域模型()
    {
        var dto = new ChatCompletionResponseDto
        {
            Id = "resp-1",
            Model = "gpt-test",
            Choices =
            [
                new ChoiceDto
                {
                    Message = new MessageDto
                    {
                        Role = "assistant",
                        Content = "回答",
                        ToolCalls =
                        [
                            new ToolCallDto
                            {
                                Id = "c1",
                                Function = new FunctionCallDto { Name = "echo", Arguments = """{"a":1}""" },
                            },
                        ],
                    },
                    FinishReason = "tool_calls",
                },
            ],
            Usage = new UsageDto { PromptTokens = 10, CompletionTokens = 5, TotalTokens = 15 },
        };

        var response = OpenAiProtocolMapper.ToResponse(dto);

        response.Content.Should().Be("回答");
        response.ToolCalls.Should().HaveCount(1);
        response.ToolCalls[0].FunctionName.Should().Be("echo");
        response.FinishReason.Should().Be(FinishReason.ToolCalls);
        response.Usage!.TotalTokens.Should().Be(15);
        response.ResponseId.Should().Be("resp-1");
    }

    [Fact]
    public void ToResponse_带明细的用量_映射缓存与推理token()
    {
        var dto = new ChatCompletionResponseDto
        {
            Choices =
            [
                new ChoiceDto
                {
                    Message = new MessageDto { Role = "assistant", Content = "回答" },
                    FinishReason = "stop",
                },
            ],
            Usage = new UsageDto
            {
                PromptTokens = 10,
                CompletionTokens = 5,
                TotalTokens = 15,
                PromptTokensDetails = new PromptTokensDetailsDto { CachedTokens = 4 },
                CompletionTokensDetails = new CompletionTokensDetailsDto { ReasoningTokens = 2 },
            },
        };

        var response = OpenAiProtocolMapper.ToResponse(dto);

        response.Usage!.CacheReadTokens.Should().Be(4);
        response.Usage.ReasoningTokens.Should().Be(2);
        response.Usage.CacheWriteTokens.Should().Be(0);
    }

    [Fact]
    public void ToResponse_缺少明细的用量_细分桶按零处理()
    {
        var dto = new ChatCompletionResponseDto
        {
            Choices =
            [
                new ChoiceDto
                {
                    Message = new MessageDto { Role = "assistant", Content = "回答" },
                    FinishReason = "stop",
                },
            ],
            Usage = new UsageDto { PromptTokens = 10, CompletionTokens = 5, TotalTokens = 15 },
        };

        var response = OpenAiProtocolMapper.ToResponse(dto);

        response.Usage!.CacheReadTokens.Should().Be(0);
        response.Usage.ReasoningTokens.Should().Be(0);
    }

    [Fact]
    public void ToResponse_缺少choices_抛出协议异常()
    {
        var dto = new ChatCompletionResponseDto();

        var act = () => OpenAiProtocolMapper.ToResponse(dto);

        act.Should().Throw<Abstractions.Exceptions.ProtocolException>();
    }

    [Fact]
    public void ToChunk_工具调用分片_映射为增量片段()
    {
        var dto = new ChatCompletionResponseDto
        {
            Choices =
            [
                new ChoiceDto
                {
                    Delta = new DeltaDto
                    {
                        Content = "部分",
                        ToolCalls =
                        [
                            new ToolCallDeltaDto
                            {
                                Index = 0,
                                Id = "c1",
                                Function = new FunctionCallDeltaDto { Name = "echo", Arguments = """{"a":""" },
                            },
                        ],
                    },
                },
            ],
        };

        var chunk = OpenAiProtocolMapper.ToChunk(dto);

        chunk.Should().NotBeNull();
        chunk!.ContentDelta.Should().Be("部分");
        chunk.ToolCallDeltas.Should().HaveCount(1);
        chunk.ToolCallDeltas[0].Index.Should().Be(0);
        chunk.ToolCallDeltas[0].ArgumentsDelta.Should().Be("""{"a":""");
    }

    [Fact]
    public void ToChunk_仅含usage的尾包_返回仅含用量的片段()
    {
        var dto = new ChatCompletionResponseDto
        {
            Choices = [],
            Usage = new UsageDto { PromptTokens = 1, CompletionTokens = 2, TotalTokens = 3 },
        };

        var chunk = OpenAiProtocolMapper.ToChunk(dto);

        chunk.Should().NotBeNull();
        chunk!.Usage!.TotalTokens.Should().Be(3);
    }

    [Theory]
    [InlineData("stop", FinishReason.Stop)]
    [InlineData("length", FinishReason.Length)]
    [InlineData("tool_calls", FinishReason.ToolCalls)]
    [InlineData("content_filter", FinishReason.ContentFilter)]
    [InlineData("something_new", FinishReason.Unknown)]
    public void ParseFinishReason_协议取值_映射为枚举(string raw, FinishReason expected)
    {
        OpenAiProtocolMapper.ParseFinishReason(raw).Should().Be(expected);
    }
}
