using ReActAgent.Hosting.Shared.Extensions;

namespace ReActAgent.Tests.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Observability;
using ReActAgent.Hosting.Shared;

/// <summary>
/// 验证配置段到选项类型的绑定。
/// </summary>
/// <remarks>
/// 绑定集中在一处后，任何漏绑都只影响全部配置段——
/// 因此这里逐段断言，而不是只测其中一段。
/// </remarks>
public sealed class ConfigurationExtensionsTests
{
    [Fact]
    public void 绑定全部配置段_配置了Hooks段_选项取到配置值()
    {
        // Hooks 段此前只注册了选项类型、没有绑定配置源：
        // 用户写进配置文件的 FailClosed 会被静默忽略。
        var options = Bind<AgentHooksOptions>(("Hooks:FailClosed", "true"));

        options.FailClosed.Should().BeTrue();
    }

    [Fact]
    public void 绑定全部配置段_未配置Hooks段_选项取默认值()
    {
        var options = Bind<AgentHooksOptions>(("Agent:MaxIterations", "3"));

        options.FailClosed.Should().BeFalse();
    }

    [Fact]
    public void 绑定全部配置段_配置了审批段_选项取到配置值()
    {
        var options = Bind<ToolApprovalOptions>(("Approval:RequireApproval", "false"));

        options.RequireApproval.Should().BeFalse();
    }

    [Fact]
    public void 绑定全部配置段_配置了轨迹段_选项取到配置值()
    {
        var options = Bind<TracingOptions>(("Tracing:JsonlPath", "./trace.jsonl"));

        options.JsonlPath.Should().Be("./trace.jsonl");
    }

    /// <summary>
    /// 绑定一段配置并取回对应选项。
    /// </summary>
    /// <typeparam name="TOptions">选项类型。</typeparam>
    /// <param name="pairs">键值对，键为 <c>段:键</c> 形式。</param>
    /// <returns>绑定后的选项。</returns>
    private static TOptions Bind<TOptions>(params (string Key, string Value)[] pairs)
        where TOptions : class
    {
        var services = new ServiceCollection();
        var configuration = BuildConfiguration(pairs);

        services.AddConfigurationSections(configuration);

        return services.BuildServiceProvider()
            .GetRequiredService<IOptions<TOptions>>()
            .Value;
    }

    /// <summary>
    /// 构造一份内存配置。
    /// </summary>
    /// <param name="pairs">键值对，键为 <c>段:键</c> 形式。</param>
    /// <returns>配置根对象。</returns>
    private static IConfigurationRoot BuildConfiguration(params (string Key, string Value)[] pairs)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(pairs.Select(pair =>
                new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build();
    }
}
