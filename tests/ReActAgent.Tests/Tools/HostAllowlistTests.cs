using ReActAgent.Tools;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证域名白名单的匹配规则。
/// </summary>
public sealed class HostAllowlistTests
{
    [Fact]
    public void IsAllowed_白名单为空_一律拒绝()
    {
        // 网络访问必须显式开启：空列表不得被当成"允许一切"。
        HostAllowlist.IsAllowed([], "api.example.com").Should().BeFalse();
    }

    [Fact]
    public void IsAllowed_精确域名_大小写不敏感命中()
    {
        HostAllowlist.IsAllowed(["API.Example.com"], "api.example.com").Should().BeTrue();
    }

    [Fact]
    public void IsAllowed_子域通配_命中任意子域()
    {
        HostAllowlist.IsAllowed(["*.example.com"], "api.example.com").Should().BeTrue();
    }

    [Fact]
    public void IsAllowed_子域通配_不命中裸域名()
    {
        // "*.example.com" 只覆盖子域：裸域名 example.com 不在通配范围内。
        HostAllowlist.IsAllowed(["*.example.com"], "example.com").Should().BeFalse();
    }

    [Fact]
    public void IsAllowed_域名不在名单_拒绝()
    {
        HostAllowlist.IsAllowed(["api.example.com"], "evil.test").Should().BeFalse();
    }

    [Fact]
    public void IsAllowed_名单含空白项_空白项不产生授权()
    {
        HostAllowlist.IsAllowed(["  ", ""], "api.example.com").Should().BeFalse();
    }

    [Fact]
    public void IsAllowed_主机名为空_拒绝()
    {
        HostAllowlist.IsAllowed(["api.example.com"], "  ").Should().BeFalse();
    }
}
