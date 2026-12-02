using ReActAgent.Cli;
using ReActAgent.Core.Reasoning;

namespace ReActAgent.Tests.Cli;

/// <summary>
/// 验证命令行参数的解析规则。
/// </summary>
public sealed class CommandLineOptionsTests
{
    [Theory]
    [InlineData("native", ReActMode.NativeToolCall)]
    [InlineData("NativeToolCall", ReActMode.NativeToolCall)]
    [InlineData("textual", ReActMode.Textual)]
    [InlineData("TEXTUAL", ReActMode.Textual)]
    [InlineData("auto", ReActMode.Auto)]
    public void TryParseMode_合法取值_解析出对应模式(string value, ReActMode expected)
    {
        CommandLineOptions.TryParseMode(value, out var mode).Should().BeTrue();

        mode.Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("unknown")]
    [InlineData(null)]
    public void TryParseMode_非法取值_解析失败(string? value)
    {
        CommandLineOptions.TryParseMode(value, out _).Should().BeFalse();
    }

    [Fact]
    public void Parse_模式参数_写入模式字段()
    {
        var options = CommandLineOptions.Parse(["--mode", "native", "--input", "问题"]);

        options.Mode.Should().Be("native");
        options.Input.Should().Be("问题");
    }
}
