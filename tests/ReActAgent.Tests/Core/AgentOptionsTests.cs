namespace ReActAgent.Tests.Core;

using System.Reflection;
using ReActAgent.Core;
using ReActAgent.Core.Reasoning;

/// <summary>
/// 验证运行参数的复制语义。
/// </summary>
public sealed class AgentOptionsTests
{
    [Fact]
    public void Clone_复制全部可写属性()
    {
        var options = CreateFullyPopulated();

        var clone = options.Clone();

        foreach (var property in typeof(AgentOptions)
                     .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.CanRead && p.SetMethod is not null))
        {
            var original = property.GetValue(options);
            var copied = property.GetValue(clone);

            if (original is System.Collections.IEnumerable sequence and not string)
            {
                copied.Should().BeEquivalentTo(sequence, $"属性 {property.Name} 的内容应被完整复制");
                continue;
            }

            copied.Should().Be(original, $"属性 {property.Name} 应被完整复制");
        }
    }

    [Fact]
    public void Clone_集合字段不共享引用()
    {
        // 共享引用会让派生方改动集合时影响原件。
        var options = new AgentOptions { BlockedInputKeywords = ["关键词一"] };

        var clone = options.Clone();

        clone.BlockedInputKeywords.Should().NotBeSameAs(options.BlockedInputKeywords);
        clone.BlockedInputKeywords.Should().BeEquivalentTo(options.BlockedInputKeywords);
    }

    [Fact]
    public void Clone_修改副本_不影响原件()
    {
        var options = new AgentOptions { MaxIterations = 12, SystemPrompt = "原提示词" };

        var clone = options.Clone();
        clone.MaxIterations = 3;
        clone.SystemPrompt = "新提示词";

        options.MaxIterations.Should().Be(12);
        options.SystemPrompt.Should().Be("原提示词");
    }

    /// <summary>
    /// 构造一份每个字段都取非默认值的参数对象。
    /// </summary>
    /// <returns>参数对象。</returns>
    private static AgentOptions CreateFullyPopulated()
    {
        return new AgentOptions
        {
            Mode = ReActMode.Textual,
            MaxIterations = 42,
            MaxModelRetries = 7,
            RetryBaseDelay = TimeSpan.FromSeconds(3),
            Temperature = 0.7,
            MaxTokens = 999,
            Stream = false,
            ParallelToolCalls = false,
            MaxConsecutiveErrors = 9,
            ToolTimeout = TimeSpan.FromSeconds(11),
            MaxToolOutputChars = 1234,
            SystemPrompt = "自定义提示词",
            EnableSessionMemory = false,
            MaxContextChars = 5000,
            MaxContextTokens = 600,
            BlockedInputKeywords = ["关键词一", "关键词二"],
            EnablePlanning = true,
            EnableReflection = true,
            MaxOutputChars = 77,
            ResponseFormatType = "json_object",
            ResponseFormatSchema = """{"type":"object"}""",
            TaskTimeout = TimeSpan.FromSeconds(13)
        };
    }
}
