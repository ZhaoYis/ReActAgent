using ReActAgent.Core.Reasoning.Textual;

namespace ReActAgent.Tests.Core;

public sealed class TextualParserTests
{
    [Fact]
    public void Parse_标准格式_提取思考与动作()
    {
        var result = TextualResponseParser.Parse("""
                                                 Thought: 我需要先查询
                                                 Action: search
                                                 Action Input: {"query":"天气"}
                                                 """);

        result.Thought.Should().Be("我需要先查询");
        result.Actions.Should().HaveCount(1);
        result.Actions[0].ToolName.Should().Be("search");
        result.Actions[0].ArgumentsJson.Should().Be("""{"query":"天气"}""");
        result.FinalAnswer.Should().BeNull();
    }

    [Fact]
    public void Parse_关键字大小写不同_仍能解析()
    {
        var result = TextualResponseParser.Parse("""
                                                 thought: 想一下
                                                 action: search
                                                 action input: {"q":1}
                                                 """);

        result.Thought.Should().Be("想一下");
        result.Actions.Should().HaveCount(1);
        result.Actions[0].ToolName.Should().Be("search");
    }

    [Fact]
    public void Parse_ActionInput被代码块包裹_剥离后解析为JSON()
    {
        var result = TextualResponseParser.Parse("""
                                                 Action: calc
                                                 Action Input:
                                                 ```json
                                                 {"expression":"1+1"}
                                                 ```
                                                 """);

        result.Actions.Should().HaveCount(1);
        result.Actions[0].ArgumentsJson.Should().Be("""{"expression":"1+1"}""");
    }

    [Fact]
    public void Parse_ActionInput为多行JSON_拼接后仍为合法JSON()
    {
        var result = TextualResponseParser.Parse("""
                                                 Action: calc
                                                 Action Input: {
                                                   "expression": "1+1",
                                                   "precision": 2
                                                 }
                                                 """);

        result.Actions.Should().HaveCount(1);
        result.Actions[0].ArgumentsJson.Should().Contain("precision");
        result.Actions[0].ArgumentsJson.Should().StartWith("{");
    }

    [Fact]
    public void Parse_ActionInput为纯文本_包装为input字段()
    {
        var result = TextualResponseParser.Parse("""
                                                 Action: echo
                                                 Action Input: 你好世界
                                                 """);

        result.Actions.Should().HaveCount(1);
        result.Actions[0].ArgumentsJson.Should().Be("""{"input":"你好世界"}""");
    }

    [Fact]
    public void Parse_ActionInput为数字_包装为input字段且保留数值类型()
    {
        var result = TextualResponseParser.Parse("""
                                                 Action: echo
                                                 Action Input: 42
                                                 """);

        result.Actions.Should().HaveCount(1);
        result.Actions[0].ArgumentsJson.Should().Be("""{"input":42}""");
    }

    [Fact]
    public void Parse_单条回复包含多个Action_全部提取()
    {
        var result = TextualResponseParser.Parse("""
                                                 Action: first
                                                 Action Input: {"a":1}
                                                 Action: second
                                                 Action Input: {"b":2}
                                                 """);

        result.Actions.Should().HaveCount(2);
        result.Actions[0].ToolName.Should().Be("first");
        result.Actions[1].ToolName.Should().Be("second");
    }

    [Fact]
    public void Parse_存在最终答案_优先返回最终答案()
    {
        var result = TextualResponseParser.Parse("""
                                                 Thought: 思考
                                                 Final Answer: 答案是 42
                                                 """);

        result.FinalAnswer.Should().Be("答案是 42");
        result.Actions.Should().BeEmpty();
    }

    [Fact]
    public void Parse_最终答案跨多行_完整保留()
    {
        var result = TextualResponseParser.Parse("""
                                                 Final Answer: 第一行
                                                 第二行
                                                 """);

        result.FinalAnswer.Should().Be("第一行\n第二行");
    }

    [Fact]
    public void Parse_空文本_返回空结果()
    {
        var result = TextualResponseParser.Parse("   ");

        result.Thought.Should().BeNull();
        result.Actions.Should().BeEmpty();
        result.FinalAnswer.Should().BeNull();
    }

    [Fact]
    public void Parse_缺少ActionInput_参数归一化为空对象()
    {
        var result = TextualResponseParser.Parse("""
                                                 Action: echo
                                                 """);

        result.Actions.Should().HaveCount(1);
        result.Actions[0].ArgumentsJson.Should().Be("{}");
    }
}
