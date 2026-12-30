using System.Text.Json;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Reasoning;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证系统提示词模板的构造规则。
/// </summary>
public sealed class PromptBuilderTests
{
    [Fact]
    public void BuildSystemPrompt_文本模式_工具清单只出现一次()
    {
        var builder = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.Textual }));

        var prompt = builder.BuildSystemPrompt([Tool("calculator", "计算表达式")]);

        // 文本模式的工具清单必须写进提示词，但只能写一份：
        // 写两遍会白白消耗上下文 token，也会让模型看到两个工具列表。
        CountOccurrences(prompt, "可用工具：").Should().Be(1);
        CountOccurrences(prompt, "calculator").Should().Be(1);
    }

    [Fact]
    public void BuildSystemPrompt_原生模式_工具清单只出现一次()
    {
        var builder = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall }));

        var prompt = builder.BuildSystemPrompt([Tool("calculator", "计算表达式")]);

        CountOccurrences(prompt, "可用工具：").Should().Be(1);
        CountOccurrences(prompt, "calculator").Should().Be(1);
    }

    [Fact]
    public void BuildSystemPrompt_文本模式_仍包含协议格式说明()
    {
        var builder = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.Textual }));

        var prompt = builder.BuildSystemPrompt([Tool("calculator", "计算表达式")]);

        prompt.Should().Contain("Thought:");
        prompt.Should().Contain("Action Input:");
        prompt.Should().Contain("Final Answer:");
    }

    [Fact]
    public void BuildSystemPrompt_无可用工具_提示模型直接作答()
    {
        var builder = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.Textual }));

        var prompt = builder.BuildSystemPrompt([]);

        prompt.Should().Contain("当前没有可用工具");
    }

    [Fact]
    public void BuildSystemPrompt_两种模式_共用准则各只出现一次()
    {
        var native = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall }))
            .BuildSystemPrompt([]);
        var textual = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.Textual }))
            .BuildSystemPrompt([]);

        // 共用准则只写一份：两处措辞漂移会让模型在不同模式下得到不同的行为约束。
        CountOccurrences(native, "工具返回错误时，根据错误信息调整参数后重试").Should().Be(1);
        CountOccurrences(textual, "工具返回错误时，根据错误信息调整参数后重试").Should().Be(1);
        CountOccurrences(native, "信息足够时直接给出最终答案").Should().Be(1);
        CountOccurrences(textual, "信息足够时直接给出最终答案").Should().Be(1);
    }

    [Fact]
    public void BuildSystemPrompt_两种模式_都含工作准则小节()
    {
        var native = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall }))
            .BuildSystemPrompt([]);
        var textual = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.Textual }))
            .BuildSystemPrompt([]);

        native.Should().Contain("【工作准则】");
        textual.Should().Contain("【工作准则】");
    }

    [Fact]
    public void BuildSystemPrompt_可选参数_显式标注可选()
    {
        var builder = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall }));

        var prompt = builder.BuildSystemPrompt([ToolWithParameter("query", "string", false)]);

        prompt.Should().Contain("（可选）");
    }

    [Fact]
    public void BuildSystemPrompt_必填参数_不标注可选()
    {
        var builder = new ReActPromptBuilder(Options.Create(new AgentOptions { Mode = ReActMode.NativeToolCall }));

        var prompt = builder.BuildSystemPrompt([ToolWithParameter("query", "string", true)]);

        prompt.Should().Contain("\"query\": \"string\"");
        prompt.Should().NotContain("（可选）");
    }

    /// <summary>
    /// 构造一个最小工具定义。
    /// </summary>
    private static ToolDefinition Tool(string name, string description)
    {
        return new ToolDefinition
        {
            Type = "function",
            Function = new ToolFunctionDefinition
            {
                Name = name,
                Description = description,
                Parameters = JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement.Clone()
            }
        };
    }

    /// <summary>
    /// 构造一个带单个参数的工具定义。
    /// </summary>
    /// <param name="name">参数名。</param>
    /// <param name="type">参数类型。</param>
    /// <param name="required">是否为必填参数。</param>
    /// <returns>工具定义。</returns>
    private static ToolDefinition ToolWithParameter(string name, string type, bool required)
    {
        var schema = new Dictionary<string, object?>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object?>
            {
                [name] = new Dictionary<string, object?> { ["type"] = type }
            }
        };

        if (required)
        {
            schema["required"] = new[] { name };
        }

        return new ToolDefinition
        {
            Type = "function",
            Function = new ToolFunctionDefinition
            {
                Name = "search",
                Description = "检索",
                Parameters = JsonDocument.Parse(JsonSerializer.Serialize(schema)).RootElement.Clone()
            }
        };
    }

    /// <summary>
    /// 统计子串在文本中出现的次数。
    /// </summary>
    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;

        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
