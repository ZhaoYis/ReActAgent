namespace ReActAgent.Tools;

/// <summary>
/// 域名白名单的匹配规则。
/// </summary>
/// <remarks>
/// <para><b>用途：</b>把"某个主机名是否在允许列表内"集中到一处，
/// 避免每个联网工具各写一份、各漏一种写法。</para>
/// <para><b>为什么必须只有一份：</b>白名单是安全边界，规则一旦漂移，
/// 就会出现"一个工具放行、另一个工具拒绝"的分裂行为——
/// 攻击者只需挑那个放行的工具即可。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
internal static class HostAllowlist
{
    /// <summary>
    /// 判断主机名是否命中允许列表。
    /// </summary>
    /// <param name="patterns">允许列表；支持精确域名与 <c>*.</c> 前缀的子域通配。</param>
    /// <param name="host">待判断的主机名。</param>
    /// <returns>命中返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// <para>匹配规则：</para>
    /// <list type="bullet">
    /// <item><description>精确域名：忽略大小写全等；</description></item>
    /// <item><description><c>*.example.com</c>：匹配任意以 <c>.example.com</c> 结尾的主机名；</description></item>
    /// <item><description>空白模式一律跳过，不产生任何授权。</description></item>
    /// </list>
    /// <para>列表为空时返回 <see langword="false"/>：网络访问必须显式开启。</para>
    /// </remarks>
    public static bool IsAllowed(IEnumerable<string> patterns, string host)
    {
        ArgumentNullException.ThrowIfNull(patterns);

        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        foreach (var pattern in patterns)
        {
            if (string.IsNullOrWhiteSpace(pattern))
            {
                continue;
            }

            var trimmed = pattern.Trim();

            if (trimmed.StartsWith("*.", StringComparison.Ordinal))
            {
                if (host.EndsWith(trimmed[1..], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                continue;
            }

            if (string.Equals(host, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
