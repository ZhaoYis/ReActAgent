using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.BuiltIn;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证内置工具的风险等级标注。
/// </summary>
public sealed class ToolRiskTests
{
    [Fact]
    public void 只读工具_风险等级为只读()
    {
        var options = new ToolOptions { SandboxRoot = "./.sandbox" };

        new ReadFileTool(Options.Create(options)).GetRisk(Call("read_file")).Should().Be(ToolRisk.ReadOnly);
        new ListDirectoryTool(Options.Create(options)).GetRisk(Call("list_directory")).Should().Be(ToolRisk.ReadOnly);
        new CalculatorTool().GetRisk(Call("calculator")).Should().Be(ToolRisk.ReadOnly);
        new DateTimeTool().GetRisk(Call("current_time")).Should().Be(ToolRisk.ReadOnly);
    }

    [Fact]
    public void 写文件工具_风险等级为有副作用()
    {
        var options = new ToolOptions { SandboxRoot = "./.sandbox" };

        new WriteFileTool(Options.Create(options)).GetRisk(Call("write_file")).Should().Be(ToolRisk.Mutating);
    }

    [Fact]
    public void Shell工具_风险等级为高风险()
    {
        var options = new ToolOptions { EnableShellTool = true };

        new ShellTool(Options.Create(options)).GetRisk(Call("run_shell")).Should().Be(ToolRisk.Dangerous);
    }

    [Fact]
    public void Http工具_只读方法为只读其余为有副作用()
    {
        var tool = new HttpTool(Options.Create(new ToolOptions()));

        tool.GetRisk(Call("http_request", """{"method":"GET"}""")).Should().Be(ToolRisk.ReadOnly);
        tool.GetRisk(Call("http_request", """{"method":"head"}""")).Should().Be(ToolRisk.ReadOnly);
        tool.GetRisk(Call("http_request", """{"method":"POST"}""")).Should().Be(ToolRisk.Mutating);
        tool.GetRisk(Call("http_request", """{"method":"DELETE"}""")).Should().Be(ToolRisk.Mutating);
    }

    [Fact]
    public void Http工具_参数非法时按有副作用处理()
    {
        var tool = new HttpTool(Options.Create(new ToolOptions()));

        tool.GetRisk(Call("http_request", "{ 不是合法 JSON")).Should().Be(ToolRisk.Mutating);
    }

    [Fact]
    public void Http工具_方法缺省时按只读处理()
    {
        var tool = new HttpTool(Options.Create(new ToolOptions()));

        // 执行侧把缺省的 method 解析为 GET，风险判定必须一致：
        // 否则纯只读请求会平白多一次人工确认。
        tool.GetRisk(Call("http_request", """{"url":"https://example.com"}""")).Should().Be(ToolRisk.ReadOnly);
        tool.GetRisk(Call("http_request", """{"method":""}""")).Should().Be(ToolRisk.ReadOnly);
        tool.GetRisk(Call("http_request", """{"method":null}""")).Should().Be(ToolRisk.ReadOnly);
        tool.GetRisk(Call("http_request")).Should().Be(ToolRisk.ReadOnly);
    }

    [Fact]
    public void Http工具_方法不是字符串时按有副作用处理()
    {
        var tool = new HttpTool(Options.Create(new ToolOptions()));

        // 非字符串方法在反序列化阶段就会失败，执行不可能成功。
        tool.GetRisk(Call("http_request", """{"method":123}""")).Should().Be(ToolRisk.Mutating);
    }

    private static ToolCall Call(string name, string arguments = "{}")
    {
        return new ToolCall { Id = "c1", FunctionName = name, ArgumentsJson = arguments };
    }
}
