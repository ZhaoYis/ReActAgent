namespace ReActAgent.Tests.Cli;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Cli;
using ReActAgent.Core.Execution;

/// <summary>
/// 验证配置段到选项类型的绑定。
/// </summary>
public sealed class CliConfigurationTests
{
    [Fact]
    public void BindPlainSections_配置了Hooks段_选项取到配置值()
    {
        // Hooks 段此前只注册了选项类型、没有绑定配置源：
        // 用户写进配置文件的 FailClosed 会被静默忽略。
        var services = new ServiceCollection();
        var configuration = BuildConfiguration(("Hooks:FailClosed", "true"));

        CliConfiguration.BindPlainSections(services, configuration);

        var options = services.BuildServiceProvider()
            .GetRequiredService<IOptions<AgentHooksOptions>>()
            .Value;

        options.FailClosed.Should().BeTrue();
    }

    [Fact]
    public void BindPlainSections_未配置Hooks段_选项取默认值()
    {
        var services = new ServiceCollection();
        var configuration = BuildConfiguration(("Agent:MaxIterations", "3"));

        CliConfiguration.BindPlainSections(services, configuration);

        var options = services.BuildServiceProvider()
            .GetRequiredService<IOptions<AgentHooksOptions>>()
            .Value;

        options.FailClosed.Should().BeFalse();
    }

    /// <summary>
    /// 构造一份内存配置。
    /// </summary>
    /// <param name="pairs">键值对，键为 <c>段:键</c> 形式。</param>
    /// <returns>配置根对象。</returns>
    private static IConfigurationRoot BuildConfiguration(params (string Key, string Value)[] pairs) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(pairs.Select(pair =>
                new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build();
}
