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
        var tool = new ShellTool(Options.Create(new ToolOptions { EnableShellTool = false }));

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
        var tool = new ShellTool(Options.Create(options));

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
        var tool = new ShellTool(Options.Create(options));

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
        var tool = new ShellTool(Options.Create(options));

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
        var tool = new ShellTool(Options.Create(options));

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
        var tool = new ShellTool(Options.Create(options));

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

    [Theory]
    [InlineData("sh -c \"rm -rf /\"")]
    [InlineData("bash -c \"rm -rf /\"")]
    [InlineData("env FOO=1 rm x")]
    [InlineData("xargs rm")]
    [InlineData("timeout 5 rm -rf /")]
    [InlineData("sudo rm -rf /")]
    [InlineData("eval rm -rf /")]
    [InlineData("exec rm -rf /")]
    public async Task ExecuteAsync_通过解释器或启动器绕过黑名单_被拒绝(string command)
    {
        // 命令名黑名单只看得见 arguments[0]，
        // 解释器与启动器会把真正的危险命令包在参数里——这类入口必须单独拦截。
        var options = new ToolOptions { EnableShellTool = true };
        var tool = new ShellTool(Options.Create(options));

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = $$"""{"command":{{System.Text.Json.JsonSerializer.Serialize(command)}}}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("黑名单");
    }

    [Fact]
    public async Task ExecuteAsync_允许列表非空且命令不在名单内_被拒绝()
    {
        var options = new ToolOptions { EnableShellTool = true };
        options.ShellAllowedCommands.Add("ls");

        var tool = new ShellTool(Options.Create(options));

        var act = async () => await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"cat /etc/hosts"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("允许列表");
    }

    [Fact]
    public async Task ExecuteAsync_允许列表非空且命令在名单内_正常执行()
    {
        var options = new ToolOptions { EnableShellTool = true };
        options.ShellAllowedCommands.Add("echo");

        var tool = new ShellTool(Options.Create(options));

        var result = await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"echo allowed"}""",
        });

        result.Content.Should().Contain("退出码：0");
        result.Content.Should().Contain("allowed");
    }

    [Fact]
    public async Task ExecuteAsync_允许列表显式授权解释器_优先于黑名单放行()
    {
        // 允许列表是使用者显式写下的授权范围：名单内的命令一律放行，
        // 即便它在默认黑名单里（例如用户就是要用 sh）。
        var options = new ToolOptions { EnableShellTool = true };
        options.ShellAllowedCommands.Add("sh");

        var tool = new ShellTool(Options.Create(options));

        var result = await tool.ExecuteAsync(new Abstractions.Models.ToolCall
        {
            Id = "c1",
            FunctionName = "run_shell",
            ArgumentsJson = """{"command":"sh -c \"echo from-sh\""}""",
        });

        result.Content.Should().Contain("退出码：0");
        result.Content.Should().Contain("from-sh");
    }
}
