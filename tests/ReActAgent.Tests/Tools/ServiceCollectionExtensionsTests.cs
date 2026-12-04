using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Tools;
using ReActAgent.Tools.Extensions;
using ReActAgent.Tools.Options;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证工具层的依赖注入装配。
/// </summary>
public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddBuiltInTools_注册内置工具_不含Shell工具()
    {
        using var provider = new ServiceCollection()
            .AddBuiltInTools()
            .BuildServiceProvider();

        var registry = provider.GetRequiredService<ToolRegistry>();

        registry.Definitions.Select(d => d.Function.Name).Should().BeEquivalentTo(
        [
            "calculator",
            "current_time",
            "read_file",
            "write_file",
            "list_directory",
            "http_request",
            "ask_user",
        ]);
    }

    [Fact]
    public void AddBuiltInTools_关闭提问工具_不注册ask_user()
    {
        using var provider = new ServiceCollection()
            .AddBuiltInTools(options => options.EnableAskUserTool = false)
            .BuildServiceProvider();

        var registry = provider.GetRequiredService<ToolRegistry>();

        registry.Definitions.Select(d => d.Function.Name).Should().NotContain("ask_user");
    }

    [Fact]
    public void AddBuiltInTools_开启Shell工具_注册run_shell()
    {
        using var provider = new ServiceCollection()
            .AddBuiltInTools(options => options.EnableShellTool = true)
            .BuildServiceProvider();

        var registry = provider.GetRequiredService<ToolRegistry>();

        registry.Definitions.Select(d => d.Function.Name).Should().Contain("run_shell");
    }

    [Fact]
    public void AddBuiltInTools_默认关闭Shell工具_不注册run_shell()
    {
        using var provider = new ServiceCollection()
            .AddBuiltInTools()
            .BuildServiceProvider();

        var registry = provider.GetRequiredService<ToolRegistry>();

        registry.Definitions.Select(d => d.Function.Name).Should().NotContain("run_shell");
    }

    [Fact]
    public void AddBuiltInTools_注册IToolRegistry_与具体类型一致()
    {
        using var provider = new ServiceCollection()
            .AddBuiltInTools()
            .BuildServiceProvider();

        provider.GetRequiredService<IToolRegistry>()
            .Should().BeSameAs(provider.GetRequiredService<ToolRegistry>());
    }

    [Fact]
    public void AddBuiltInTools_配置工具选项_选项按配置生效()
    {
        using var provider = new ServiceCollection()
            .AddBuiltInTools(options =>
            {
                options.SandboxRoot = "/tmp/sandbox";
                options.AllowedHosts.Add("example.com");
                options.AllowedMethods.Add("POST");
            })
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<ToolOptions>>().Value;

        options.SandboxRoot.Should().Be("/tmp/sandbox");
        options.AllowedHosts.Should().Contain("example.com");
        options.AllowedMethods.Should().Contain("POST");
    }

    [Fact]
    public void 构造_服务集合为null_抛出ArgumentNullException()
    {
        var act = () => ServiceCollectionExtensions.AddBuiltInTools(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void 绑定配置_命令列表为追加语义_默认黑名单不可被配置削弱()
    {
        // 配置绑定对只读集合是"追加"而不是"替换"：
        // 用户配置只能往默认黑名单里加，不能把默认项删掉。
        // 这条契约由本用例钉住——一旦改成替换语义，默认黑名单就形同虚设。
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Tools:ShellCommandBlacklist:0"] = "my-dangerous-tool",
                ["Tools:ShellAllowedCommands:0"] = "ls",
                ["Tools:ShellAllowedCommands:1"] = "cat",
            })
            .Build();

        var options = new ToolOptions();
        configuration.GetSection(ToolOptions.SectionName).Bind(options);

        options.ShellCommandBlacklist.Should().Contain("rm").And.Contain("my-dangerous-tool");
        options.ShellAllowedCommands.Should().Equal("ls", "cat");
    }
}
