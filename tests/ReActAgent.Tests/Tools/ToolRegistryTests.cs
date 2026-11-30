using System.Text.Json;
using ReActAgent.Tools;

namespace ReActAgent.Tests.Tools;

public sealed class ToolRegistryTests
{
    [Fact]
    public void Register_注册工具_可按名称解析()
    {
        var registry = new ToolRegistry();
        registry.Register(new RecordingTool { ToolName = "alpha" });

        registry.Contains("alpha").Should().BeTrue();
        registry.Resolve("alpha").Name.Should().Be("alpha");
    }

    [Fact]
    public void Register_同名工具_抛出异常()
    {
        var registry = new ToolRegistry();
        registry.Register(new RecordingTool { ToolName = "alpha" });

        var act = () => registry.Register(new RecordingTool { ToolName = "alpha" });

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Resolve_工具不存在_抛出工具未找到异常()
    {
        var registry = new ToolRegistry();

        var act = () => registry.Resolve("missing");

        act.Should().Throw<Abstractions.Exceptions.ToolNotFoundException>();
    }

    [Fact]
    public void Definitions_包含全部工具_按名称排序且含Schema()
    {
        var registry = new ToolRegistry();
        registry.Register(new RecordingTool { ToolName = "zeta" });
        registry.Register(new RecordingTool { ToolName = "alpha" });

        var definitions = registry.Definitions;

        definitions.Should().HaveCount(2);
        definitions[0].Function.Name.Should().Be("alpha");
        definitions[0].Function.Parameters.ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Fact]
    public void CompositeToolRegistry_合并多个来源_同名工具以先注册者为准()
    {
        var first = new ToolRegistry();
        first.Register(new RecordingTool { ToolName = "shared" });

        var second = new ToolRegistry();
        second.Register(new RecordingTool { ToolName = "shared" });
        second.Register(new RecordingTool { ToolName = "other" });

        var composite = new CompositeToolRegistry([first, second]);

        composite.Definitions.Should().HaveCount(2);
        composite.Resolve("shared").Should().BeSameAs(first.Resolve("shared"));
    }

    [Fact]
    public void CompositeToolRegistry_包含不存在的名称_解析时抛出异常()
    {
        var composite = new CompositeToolRegistry([new ToolRegistry()]);

        var act = () => composite.Resolve("missing");

        act.Should().Throw<Abstractions.Exceptions.ToolNotFoundException>();
    }
}
