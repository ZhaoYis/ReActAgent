using ReActAgent.Tools.BuiltIn;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tests.Tools;

public sealed class FileToolTests
{
    [Fact]
    public async Task ExecuteAsync_读取沙箱内文件_返回文件内容()
    {
        using var sandbox = new TempSandbox();
        sandbox.WriteFile("notes/a.txt", "你好");

        var tool = new ReadFileTool(Options.Create(new ToolOptions { SandboxRoot = sandbox.Root }));

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "read_file",
            ArgumentsJson = """{"path":"notes/a.txt"}""",
        });

        result.Content.Should().Be("你好");
    }

    [Fact]
    public async Task ExecuteAsync_路径穿越沙箱_被拒绝()
    {
        using var sandbox = new TempSandbox();

        var tool = new ReadFileTool(Options.Create(new ToolOptions { SandboxRoot = sandbox.Root }));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "read_file",
            ArgumentsJson = """{"path":"../escape.txt"}""",
        });

        var exception = await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        exception.Which.Message.Should().Contain("沙箱");
    }

    [Fact]
    public async Task ExecuteAsync_使用绝对路径_被拒绝()
    {
        using var sandbox = new TempSandbox();

        var tool = new ReadFileTool(Options.Create(new ToolOptions { SandboxRoot = sandbox.Root }));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "read_file",
            ArgumentsJson = $$"""{"path":"{{Path.Combine(sandbox.Root, "x.txt")}}"}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_文件不存在_抛出工具执行异常()
    {
        using var sandbox = new TempSandbox();

        var tool = new ReadFileTool(Options.Create(new ToolOptions { SandboxRoot = sandbox.Root }));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "read_file",
            ArgumentsJson = """{"path":"missing.txt"}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
    }

    [Fact]
    public async Task ExecuteAsync_写入文件_文件内容被更新()
    {
        using var sandbox = new TempSandbox();

        var tool = new WriteFileTool(Options.Create(new ToolOptions { SandboxRoot = sandbox.Root }));

        await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "write_file",
            ArgumentsJson = """{"path":"out/a.txt","content":"内容"}""",
        });

        File.ReadAllText(Path.Combine(sandbox.Root, "out", "a.txt")).Should().Be("内容");
    }

    [Fact]
    public async Task ExecuteAsync_写入路径穿越沙箱_被拒绝且不产生文件()
    {
        using var sandbox = new TempSandbox();

        var tool = new WriteFileTool(Options.Create(new ToolOptions { SandboxRoot = sandbox.Root }));

        var act = async () => await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "write_file",
            ArgumentsJson = """{"path":"../escape.txt","content":"x"}""",
        });

        await act.Should().ThrowAsync<Abstractions.Exceptions.ToolExecutionException>();
        File.Exists(Path.Combine(Path.GetDirectoryName(sandbox.Root)!, "escape.txt")).Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteAsync_列出目录_返回条目清单()
    {
        using var sandbox = new TempSandbox();
        sandbox.WriteFile("a.txt", "1");
        sandbox.WriteFile("sub/b.txt", "2");

        var tool = new ListDirectoryTool(Options.Create(new ToolOptions { SandboxRoot = sandbox.Root }));

        var result = await tool.ExecuteAsync(new ToolCall
        {
            Id = "c1",
            FunctionName = "list_directory",
            ArgumentsJson = """{"path":"."}""",
        });

        result.Content.Should().Contain("a.txt");
        result.Content.Should().Contain("sub");
    }
}
