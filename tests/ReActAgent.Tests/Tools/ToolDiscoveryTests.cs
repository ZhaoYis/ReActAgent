using System.Reflection;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证基于特性的工具自动发现。
/// </summary>
public sealed class ToolDiscoveryTests
{
    [Fact]
    public void RegisterFromAssembly_带Tool特性的类型_被注册进注册表()
    {
        var registry = new ToolRegistry();

        var count = ToolDiscovery.RegisterFromAssembly(registry, typeof(DiscoveryTool).Assembly);

        count.Should().BeGreaterThanOrEqualTo(1);
        registry.Resolve("discovery_demo_tool").Should().BeOfType<DiscoveryTool>();
    }

    [Fact]
    public void RegisterFromAssembly_未标注Tool特性的类型_被跳过()
    {
        var registry = new ToolRegistry();

        ToolDiscovery.RegisterFromAssembly(registry, typeof(DiscoveryTool).Assembly);

        var act = () => registry.Resolve("not_discovered_tool");

        act.Should().Throw<Abstractions.Exceptions.ToolNotFoundException>();
    }

    [Fact]
    public void RegisterFromAssembly_标注特性但未实现ITool的类型_被跳过()
    {
        var registry = new ToolRegistry();

        var act = () => ToolDiscovery.RegisterFromAssembly(registry, typeof(DiscoveryTool).Assembly);

        act.Should().NotThrow();
        var resolve = () => registry.Resolve("broken_discovery_tool");
        resolve.Should().Throw<Abstractions.Exceptions.ToolNotFoundException>();
    }

    [Fact]
    public void RegisterFromAssembly_缺少无参构造的类型_被跳过()
    {
        var registry = new ToolRegistry();

        var act = () => ToolDiscovery.RegisterFromAssembly(registry, typeof(DiscoveryTool).Assembly);

        act.Should().NotThrow();
        var resolve = () => registry.Resolve("no_default_ctor_tool");
        resolve.Should().Throw<Abstractions.Exceptions.ToolNotFoundException>();
    }

    [Fact]
    public void RegisterFromAssembly_参数为null_抛出ArgumentNullException()
    {
        var act = () => ToolDiscovery.RegisterFromAssembly(null!, Assembly.GetExecutingAssembly());
        act.Should().Throw<ArgumentNullException>();

        var assemblyAct = () => ToolDiscovery.RegisterFromAssembly(new ToolRegistry(), null!);
        assemblyAct.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// 参与自动发现的测试工具。
    /// </summary>
    [Tool]
    public sealed class DiscoveryTool : ITool
    {
        public string Name => "discovery_demo_tool";

        public string Description => "用于验证自动发现的测试工具";

        /// <summary>
        /// 获取工具当前是否可用。
        /// </summary>
        public bool IsAvailable => true;

        public System.Text.Json.JsonElement ParametersSchema =>
            System.Text.Json.JsonDocument.Parse("""{"type":"object"}""").RootElement.Clone();

        public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
        {
            return Task.FromResult(ToolResult.Success(call.Id, "ok"));
        }
    }

    /// <summary>
    /// 标注了特性但未实现 ITool 的类型，应被跳过。
    /// </summary>
    [Tool]
    public sealed class NotATool
    {
    }

    /// <summary>
    /// 标注了特性但缺少无参构造函数的类型，应被跳过。
    /// </summary>
    [Tool]
    public sealed class NoDefaultConstructorTool : ITool
    {
        public NoDefaultConstructorTool(string required)
        {
            Required = required;
        }

        public string Required { get; }

        public string Name => "no_default_ctor_tool";

        public string Description => "不应被发现的类型";

        /// <summary>
        /// 获取工具当前是否可用。
        /// </summary>
        public bool IsAvailable => true;

        public System.Text.Json.JsonElement ParametersSchema =>
            System.Text.Json.JsonDocument.Parse("""{"type":"object"}""").RootElement.Clone();

        public Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
        {
            return Task.FromResult(ToolResult.Success(call.Id, "ok"));
        }
    }
}
