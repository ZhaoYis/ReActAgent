using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ReActAgent.Tools;

namespace ReActAgent.Tests.Tools;

public sealed class ToolSchemaFactoryTests
{
    private sealed record SampleParameters
    {
        [Required]
        [Description("要处理的文本")]
        public string Text { get; init; } = string.Empty;

        [Description("可选次数")]
        public int? Count { get; init; }
    }

    [Fact]
    public void CreateSchema_普通参数对象_生成对象类型的Schema()
    {
        var schema = ToolSchemaFactory.CreateSchema<SampleParameters>();

        schema.GetProperty("type").GetString().Should().Be("object");
        schema.GetProperty("properties").GetProperty("text").GetProperty("type").GetString().Should().Be("string");
    }

    [Fact]
    public void CreateSchema_带Required特性_列入必填列表()
    {
        var schema = ToolSchemaFactory.CreateSchema<SampleParameters>();

        schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Should().Contain("text");
    }

    [Fact]
    public void CreateSchema_可空类型_不列入必填列表()
    {
        var schema = ToolSchemaFactory.CreateSchema<SampleParameters>();

        schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Should().NotContain("count");
    }

    [Fact]
    public void CreateSchema_带Description特性_写入description字段()
    {
        var schema = ToolSchemaFactory.CreateSchema<SampleParameters>();

        schema.GetProperty("properties").GetProperty("text").GetProperty("description").GetString()
            .Should().Be("要处理的文本");
    }
}
