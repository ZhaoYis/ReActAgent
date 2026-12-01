using System.Text.Json;
using ReActAgent.Core.Prompting;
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
        var builder = new ReActPromptBuilder(ReActMode.Textual);

        var prompt = builder.BuildSystemPrompt([Tool("calculator", "计算表达式")]);

        // 文本模式的工具清单必须写进提示词，但只能写一份：
        // 写两遍会白白消耗上下文 token，也会让模型看到两个工具列表。
        CountOccurrences(prompt, "可用工具：").Should().Be(1);
        CountOccurrences(prompt, "calculator").Should().Be(1);
    }

    [Fact]
    public void BuildSystemPrompt_原生模式_工具清单只出现一次()
    {
        var builder = new ReActPromptBuilder(ReActMode.NativeToolCall);

        var prompt = builder.BuildSystemPrompt([Tool("calculator", "计算表达式")]);

        CountOccurrences(prompt, "可用工具：").Should().Be(1);
        CountOccurrences(prompt, "calculator").Should().Be(1);
    }

    [Fact]
    public void BuildSystemPrompt_文本模式_仍包含协议格式说明()
    {
        var builder = new ReActPromptBuilder(ReActMode.Textual);

        var prompt = builder.BuildSystemPrompt([Tool("calculator", "计算表达式")]);

        prompt.Should().Contain("Thought:");
        prompt.Should().Contain("Action Input:");
        prompt.Should().Contain("Final Answer:");
    }

    [Fact]
    public void BuildSystemPrompt_无可用工具_提示模型直接作答()
    {
        var builder = new ReActPromptBuilder(ReActMode.Textual);

        var prompt = builder.BuildSystemPrompt([]);

        prompt.Should().Contain("当前没有可用工具");
    }

    /// <summary>
    /// 构造一个最小工具定义。
    /// </summary>
    private static ToolDefinition Tool(string name, string description) => new()
    {
        Type = "function",
        Function = new ToolFunctionDefinition
        {
            Name = name,
            Description = description,
            Parameters = JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement.Clone(),
        },
    };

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
