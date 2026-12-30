using System.Text.Json;
using ReActAgent.OpenAI;

namespace ReActAgent.Tests.OpenAI;

/// <summary>
/// 验证结构化输出参数在协议层的映射。
/// </summary>
public sealed class ResponseFormatMappingTests
{
    [Fact]
    public void ToRequest_未指定结构化输出_不生成response_format字段()
    {
        var request = new ChatRequest { Messages = [ChatMessage.User("你好")] };

        var dto = OpenAiProtocolMapper.ToRequest(request, "gpt-test", new OpenAiOptions());

        dto.ResponseFormat.Should().BeNull();
    }

    [Fact]
    public void ToRequest_指定json_object_生成response_format字段()
    {
        var request = new ChatRequest
        {
            Messages = [ChatMessage.User("你好")],
            ResponseFormat = ResponseFormat.JsonObject()
        };

        var dto = OpenAiProtocolMapper.ToRequest(request, "gpt-test", new OpenAiOptions());

        dto.ResponseFormat.Should().NotBeNull();
        dto.ResponseFormat!.Type.Should().Be("json_object");
        dto.ResponseFormat.JsonSchema.Should().BeNull();
    }

    [Fact]
    public void ToRequest_指定json_schema_原样透传schema定义()
    {
        var schema = JsonDocument.Parse("""{"type":"object","properties":{"city":{"type":"string"}}}""").RootElement
            .Clone();

        var request = new ChatRequest
        {
            Messages = [ChatMessage.User("你好")],
            ResponseFormat = ResponseFormat.WithJsonSchema(schema)
        };

        var dto = OpenAiProtocolMapper.ToRequest(request, "gpt-test", new OpenAiOptions());

        dto.ResponseFormat!.Type.Should().Be("json_schema");
        dto.ResponseFormat.JsonSchema.Should().NotBeNull();
        dto.ResponseFormat.JsonSchema!.Schema.GetProperty("properties").EnumerateObject().Should().ContainSingle();
    }

    [Fact]
    public void 序列化为JSON_未启用时不含response_format字段()
    {
        var request = new ChatRequest { Messages = [ChatMessage.User("你好")] };

        var dto = OpenAiProtocolMapper.ToRequest(request, "gpt-test", new OpenAiOptions());
        var json = JsonSerializer.Serialize(dto);

        json.Should().NotContain("response_format");
    }
}
