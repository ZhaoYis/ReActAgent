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
    public void ParseMode_合法取值_解析出对应模式(string value, ReActMode expected)
    {
        CommandLineOptions.ParseMode(value).Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("unknown")]
    [InlineData(null)]
    public void ParseMode_非法取值_返回null(string? value)
    {
        // 解析失败必须能被区分出来：静默回落到某个默认值会让用户以为自己换了模式。
        CommandLineOptions.ParseMode(value).Should().BeNull();
    }

    [Fact]
    public void Parse_模式参数_写入模式字段()
    {
        var options = CommandLineOptions.Parse(["--mode", "native", "--input", "问题"]);

        options.Mode.Should().Be("native");
        options.Input.Should().Be("问题");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveSessionId_未传入_生成非空标识(string? sessionId)
    {
        var resolved = CommandLineOptions.ResolveSessionId(sessionId);

        resolved.Should().HaveLength(CommandLineOptions.SessionIdLength);
        resolved.Should().MatchRegex("^[0-9a-f]{8}$");
    }

    [Fact]
    public void ResolveSessionId_已传入_沿用原标识()
    {
        CommandLineOptions.ResolveSessionId(" demo ").Should().Be("demo");
    }

    [Fact]
    public void CreateSessionId_连续两次_互不相同()
    {
        var first = CommandLineOptions.CreateSessionId();
        var second = CommandLineOptions.CreateSessionId();

        first.Should().HaveLength(CommandLineOptions.SessionIdLength);
        second.Should().HaveLength(CommandLineOptions.SessionIdLength);
        first.Should().NotBe(second);
    }
}
