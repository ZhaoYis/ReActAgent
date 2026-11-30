using ReActAgent.Tools.BuiltIn;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证时间工具的时区处理。
/// </summary>
public sealed class DateTimeToolTests
{
    [Fact]
    public async Task ExecuteAsync_不带时区_返回本地时间与UTC时间()
    {
        var tool = new DateTimeTool();

        var result = await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "current_time",
            ArgumentsJson = "{}",
        });

        result.Content.Should().Contain("当前时间");
        result.Content.Should().Contain("UTC 时间");
        result.Content.Should().Contain(TimeZoneInfo.Local.Id);
    }

    [Fact]
    public async Task ExecuteAsync_指定UTC时区_返回UTC对应时间()
    {
        var tool = new DateTimeTool();

        var result = await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "current_time",
            ArgumentsJson = """{"timeZone":"UTC"}""",
        });

        result.Content.Should().Contain("UTC");
    }

    [Fact]
    public async Task ExecuteAsync_时区标识非法_抛出工具执行异常()
    {
        var tool = new DateTimeTool();

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "current_time",
            ArgumentsJson = """{"timeZone":"不是时区"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("无法识别的时区标识");
    }

    [Fact]
    public void 工具名与说明_符合约定()
    {
        var tool = new DateTimeTool();

        tool.Name.Should().Be("current_time");
        tool.Description.Should().Contain("时区");
    }
}
