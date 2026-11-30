using ReActAgent.Core.Reasoning;

namespace ReActAgent.Tests.Core;

public sealed class ToolCallAccumulatorTests
{
    [Fact]
    public void Add_多个分片属于同一次调用_参数按顺序拼接()
    {
        var accumulator = new ToolCallAccumulator();

        accumulator.Add(new ToolCallDelta { Index = 0, Id = "call_1", FunctionName = "echo" });
        accumulator.Add(new ToolCallDelta { Index = 0, ArgumentsDelta = "{\"text\":" });
        accumulator.Add(new ToolCallDelta { Index = 0, ArgumentsDelta = "\"hi\"}" });

        var calls = accumulator.Build();

        calls.Should().HaveCount(1);
        calls[0].Id.Should().Be("call_1");
        calls[0].FunctionName.Should().Be("echo");
        calls[0].ArgumentsJson.Should().Be("{\"text\":\"hi\"}");
    }

    [Fact]
    public void Add_多次调用_按index分别聚合()
    {
        var accumulator = new ToolCallAccumulator();

        accumulator.Add(new ToolCallDelta { Index = 0, Id = "call_0", FunctionName = "a" });
        accumulator.Add(new ToolCallDelta { Index = 1, Id = "call_1", FunctionName = "b" });
        accumulator.Add(new ToolCallDelta { Index = 0, ArgumentsDelta = "{\"x\":1}" });
        accumulator.Add(new ToolCallDelta { Index = 1, ArgumentsDelta = "{\"y\":2}" });

        var calls = accumulator.Build();

        calls.Should().HaveCount(2);
        calls[0].FunctionName.Should().Be("a");
        calls[0].ArgumentsJson.Should().Be("{\"x\":1}");
        calls[1].FunctionName.Should().Be("b");
        calls[1].ArgumentsJson.Should().Be("{\"y\":2}");
    }

    [Fact]
    public void Add_后续分片不重复携带id_保留首次取得的值()
    {
        var accumulator = new ToolCallAccumulator();

        accumulator.Add(new ToolCallDelta { Index = 0, Id = "call_1", FunctionName = "echo" });
        accumulator.Add(new ToolCallDelta { Index = 0, Id = null, FunctionName = null, ArgumentsDelta = "{}" });

        var calls = accumulator.Build();

        calls[0].Id.Should().Be("call_1");
        calls[0].FunctionName.Should().Be("echo");
    }

    [Fact]
    public void Build_没有参数_归一化为空对象()
    {
        var accumulator = new ToolCallAccumulator();
        accumulator.Add(new ToolCallDelta { Index = 0, Id = "call_1", FunctionName = "noop" });

        accumulator.Build()[0].ArgumentsJson.Should().Be("{}");
    }

    [Fact]
    public void Build_缺少id_使用序号兜底()
    {
        var accumulator = new ToolCallAccumulator();
        accumulator.Add(new ToolCallDelta { Index = 3, FunctionName = "noop" });

        accumulator.Build()[0].Id.Should().Be("call_3");
    }
}
