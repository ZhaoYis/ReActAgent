using ReActAgent.Tools.BuiltIn;

namespace ReActAgent.Tests.Tools;

public sealed class CalculatorToolTests
{
    [Theory]
    [InlineData("1+1", "2")]
    [InlineData("2*3+1", "7")]
    [InlineData("(1+2)*3", "9")]
    [InlineData("10/4", "2.5")]
    [InlineData("2^10", "1024")]
    [InlineData("7%3", "1")]
    [InlineData("-5+3", "-2")]
    public async Task ExecuteAsync_合法表达式_返回计算结果(string expression, string expected)
    {
        var tool = new CalculatorTool();

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "calculator",
            ArgumentsJson = $$"""{"expression":"{{expression}}"}"""
        });

        result.IsError.Should().BeFalse();
        result.Content.Should().Be(expected);
    }

    [Fact]
    public async Task ExecuteAsync_表达式非法_抛出工具执行异常()
    {
        var tool = new CalculatorTool();

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "calculator",
            ArgumentsJson = """{"expression":"1 +"}"""
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_表达式含非数学字符_抛出工具执行异常()
    {
        var tool = new CalculatorTool();

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "calculator",
            ArgumentsJson = """{"expression":"System.exit(1)"}"""
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_参数不是合法JSON_抛出工具执行异常()
    {
        var tool = new CalculatorTool();

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "calculator",
            ArgumentsJson = "not-json"
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public void ParametersSchema_描述expression参数_标记为必填()
    {
        var schema = new CalculatorTool().ParametersSchema;

        schema.GetProperty("type").GetString().Should().Be("object");
        schema.GetProperty("properties").GetProperty("expression").GetProperty("type").GetString().Should()
            .Be("string");
        schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Should().Contain("expression");
    }
}
