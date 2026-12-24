using System.Collections.Concurrent;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 内存会话存储跨请求共享的会话表与锁条带。
/// </summary>
internal sealed class InMemorySessionState
{
    /// <summary>
    /// 锁条带的数量。
    /// </summary>
    private const int LockStripeCount = 64;

    /// <summary>
    /// 初始化空的会话表与锁条带。
    /// </summary>
    public InMemorySessionState()
    {
        Sessions = new ConcurrentDictionary<string, AgentSession>(StringComparer.Ordinal);
        LockStripes = CreateLockStripes();
    }

    /// <summary>
    /// 获取按会话标识索引的会话表。
    /// </summary>
    public ConcurrentDictionary<string, AgentSession> Sessions { get; }

    /// <summary>
    /// 获取固定数量的锁条带。
    /// </summary>
    public object[] LockStripes { get; }

    /// <summary>
    /// 创建锁条带数组。
    /// </summary>
    /// <returns>每条带一个独立锁对象的数组。</returns>
    private static object[] CreateLockStripes()
    {
        var stripes = new object[LockStripeCount];

        for (var i = 0; i < stripes.Length; i++)
        {
            stripes[i] = new object();
        }

        return stripes;
    }
}
