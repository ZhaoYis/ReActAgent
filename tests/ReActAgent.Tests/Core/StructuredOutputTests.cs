namespace ReActAgent.Tests.Core;

using ReActAgent.Core;

/// <summary>
/// 验证结构化输出配置如何影响发往模型的请求。
/// </summary>
public sealed class StructuredOutputTests
{
    [Fact]
    public async Task 未配置结构化输出_请求不携带格式约束()
    {
        var model = new ScriptedChatModel().EnqueueText("回答");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false });

        await agent.RunAsync("问题");

        model.Requests[0].ResponseFormat.Should().BeNull();
    }

    [Fact]
    public async Task 配置json_object_请求携带格式约束()
    {
        var model = new ScriptedChatModel().EnqueueText("回答");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions { Stream = false, ResponseFormatType = "json_object" });

        await agent.RunAsync("问题");

        model.Requests[0].ResponseFormat.Should().NotBeNull();
        model.Requests[0].ResponseFormat!.Type.Should().Be("json_object");
    }

    [Fact]
    public async Task 配置json_schema且schema非法_放弃格式约束但请求照常完成()
    {
        var model = new ScriptedChatModel().EnqueueText("回答");
        var agent = TestAgentFactory.Create(
            model,
            ToolRegistryBuilder.Build(new RecordingTool()),
            new AgentOptions
            {
                Stream = false,
                ResponseFormatType = "json_schema",
                ResponseFormatSchema = "{ 这不是合法 JSON",
            });

        var result = await agent.RunAsync("问题");

        result.Content.Should().Be("回答");
        model.Requests[0].ResponseFormat.Should().BeNull();
    }
}
