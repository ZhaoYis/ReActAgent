using ReActAgent.Core.Execution;
using ReActAgent.Tools;

namespace ReActAgent.Tests.Core;

public sealed class ToolExecutorTests
{
    [Fact]
    public async Task ExecuteAsync_工具成功_返回成功结果()
    {
        var tool = new RecordingTool { Result = "ok" };
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }
        ]);

        results.Should().HaveCount(1);
        results[0].IsError.Should().BeFalse();
        results[0].Content.Should().Be("ok");
        results[0].ToolCallId.Should().Be("c1");
    }

    [Fact]
    public async Task ExecuteAsync_工具抛异常_转换为失败结果而非上抛()
    {
        var tool = new RecordingTool { Failure = new InvalidOperationException("boom") };
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }
        ]);

        results[0].IsError.Should().BeTrue();
        results[0].Content.Should().Contain("boom");
    }

    [Fact]
    public async Task ExecuteAsync_工具不存在_转换为失败结果()
    {
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(new RecordingTool()),
            Options.Create(new ToolExecutionOptions()), new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "not_exist", ArgumentsJson = "{}" }
        ]);

        results[0].IsError.Should().BeTrue();
        results[0].Content.Should().Contain("未找到");
    }

    [Fact]
    public async Task ExecuteAsync_多个调用_结果顺序与输入一致()
    {
        var tool = new RecordingTool();
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = """{"n":1}""" },
            new ToolCall { Id = "c2", FunctionName = "echo", ArgumentsJson = """{"n":2}""" },
            new ToolCall { Id = "c3", FunctionName = "echo", ArgumentsJson = """{"n":3}""" }
        ]);

        results.Select(r => r.ToolCallId).Should().Equal("c1", "c2", "c3");
    }

    [Fact]
    public async Task ExecuteAsync_输出超长_按上限截断()
    {
        var tool = new RecordingTool { Result = new string('x', 5000) };
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool),
            Options.Create(new ToolExecutionOptions { MaxOutputChars = 100 }),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }
        ]);

        results[0].Content.Length.Should().BeLessThan(200);
        results[0].Content.Should().Contain("已截断");
    }

    [Fact]
    public async Task ExecuteAsync_空输入_返回空结果()
    {
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(new RecordingTool()),
            Options.Create(new ToolExecutionOptions()), new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync([]);

        results.Should().BeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_工具成功_记录执行耗时()
    {
        var tool = new RecordingTool { Result = "ok" };
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }
        ]);

        results[0].Duration.Should().NotBeNull();
        results[0].Duration!.Value.Should().BeGreaterThanOrEqualTo(TimeSpan.Zero);
        results[0].ErrorName.Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_工具不存在_失败携带not_found身份()
    {
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(new RecordingTool()),
            Options.Create(new ToolExecutionOptions()), new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "not_exist", ArgumentsJson = "{}" }
        ]);

        results[0].ErrorName.Should().Be(ToolErrorNames.NotFound);
        results[0].Duration.Should().NotBeNull();
    }

    [Fact]
    public async Task ExecuteAsync_工具抛未预期异常_失败携带unexpected身份()
    {
        var tool = new RecordingTool { Failure = new InvalidOperationException("boom") };
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool), Options.Create(new ToolExecutionOptions()),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }
        ]);

        results[0].ErrorName.Should().Be(ToolErrorNames.Unexpected);
    }

    [Fact]
    public async Task ExecuteAsync_输出超长_记录截断标记与原始长度()
    {
        var tool = new RecordingTool { Result = new string('x', 5000) };
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool),
            Options.Create(new ToolExecutionOptions { MaxOutputChars = 100 }),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }
        ]);

        results[0].IsTruncated.Should().BeTrue();
        results[0].OutputLength.Should().Be(5000);
    }

    [Fact]
    public async Task ExecuteAsync_输出未超长_不标记截断()
    {
        var tool = new RecordingTool { Result = "ok" };
        var executor = new ToolExecutor(ToolRegistryBuilder.Build(tool),
            Options.Create(new ToolExecutionOptions { MaxOutputChars = 100 }),
            new ToolCallGuard(null, null, null, null, null));

        var results = await executor.ExecuteAsync(
        [
            new ToolCall { Id = "c1", FunctionName = "echo", ArgumentsJson = "{}" }
        ]);

        results[0].IsTruncated.Should().BeFalse();
        results[0].OutputLength.Should().BeNull();
    }
}
