using ReActAgent.Tools.BuiltIn;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证 Shell 工具的开关、黑名单与超时行为。
/// </summary>
public sealed class ShellToolTests
{
    [Fact]
    public async Task ExecuteAsync_工具未启用_被拒绝()
    {
        var tool = new ShellTool(new ToolOptions { EnableShellTool = false });

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"echo hi"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("关闭状态");
    }

    [Fact]
    public async Task ExecuteAsync_命令命中黑名单_被拒绝()
    {
        var options = new ToolOptions { EnableShellTool = true };
        var tool = new ShellTool(options);

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"rm -rf /tmp/x"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("黑名单");
    }

    [Fact]
    public async Task ExecuteAsync_命令为空_被拒绝()
    {
        var options = new ToolOptions { EnableShellTool = true };
        var tool = new ShellTool(options);

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"   "}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_命令不存在_抛出工具执行异常()
    {
        var options = new ToolOptions { EnableShellTool = true };
        var tool = new ShellTool(options);

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"/definitely/not/existing/cmd"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("无法启动命令");
    }

    [Fact]
    public async Task ExecuteAsync_命令执行超时_抛出工具执行异常()
    {
        var options = new ToolOptions { EnableShellTool = true, ShellTimeoutSeconds = 1 };
        var tool = new ShellTool(options);

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"sleep 30"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("超时");
    }

    [Fact]
    public async Task ExecuteAsync_命令正常结束_返回退出码与输出()
    {
        var options = new ToolOptions { EnableShellTool = true };
        var tool = new ShellTool(options);

        var result = await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"echo hello-shell"}""",
        });

        result.Content.Should().Contain("退出码：0");
        result.Content.Should().Contain("hello-shell");
    }

    [Fact]
    public void 构造_配置为null_抛出ArgumentNullException()
    {
        var act = () => new ShellTool(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
