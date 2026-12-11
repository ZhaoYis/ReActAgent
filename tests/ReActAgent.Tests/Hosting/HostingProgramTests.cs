namespace ReActAgent.Tests.Hosting;

using ReActAgent.Hosting;

/// <summary>
/// 验证服务宿主的进程入口行为。
/// </summary>
/// <remarks>
/// 环境名决定加载哪份配置文件：判定错一次，用户写进配置文件的
/// 私有配置就会整段不生效，而且不会有任何报错。
/// </remarks>
public sealed class HostingProgramTests
{
    [Fact]
    public void 解析环境名_显式设置的环境变量优先()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Staging");

        try
        {
            Program.ResolveEnvironment().Should().Be("Staging");
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", null);
        }
    }

    [Fact]
    public void 解析环境名_未设置时按构建类型回落()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", null);
        Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", null);

#if DEBUG
        Program.ResolveEnvironment().Should().Be("Development");
#else
        Program.ResolveEnvironment().Should().Be("Production");
#endif
    }
}
