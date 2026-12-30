using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 按存储方式从已注册的候选实现中挑选的默认工厂。
/// </summary>
/// <remarks>
/// <para>候选实现由容器提供：新增一种存储方式只需实现
/// <see cref="ISessionStore"/> 并声明自己的 <see cref="ISessionStore.Mode"/>，
/// 工厂无需改动。</para>
/// </remarks>
public sealed class SessionStoreFactory : ISessionStoreFactory
{
    private readonly IReadOnlyList<ISessionStore> _candidates;
    private readonly SessionOptions _sessionOptions;

    /// <summary>
    /// 使用容器提供的候选实现初始化工厂。
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="candidates"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public SessionStoreFactory(IEnumerable<ISessionStore> candidates, IOptions<SessionOptions> options)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(options);

        _candidates = candidates.ToArray();
        _sessionOptions = options.Value;
    }

    /// <summary>
    /// 取出与配置的存储方式匹配的实现。
    /// </summary>
    /// <returns>与该方式匹配的存储实现。</returns>
    /// <exception cref="InvalidOperationException">
    /// 没有实现声明该存储方式时抛出。
    /// </exception>
    public ISessionStore Create()
    {
        return _candidates.FirstOrDefault(candidate => candidate.Mode == _sessionOptions.Storage)
               ?? throw new InvalidOperationException(
                   $"没有注册存储方式 {_sessionOptions.Storage} 对应的会话存储。可用方式：{DescribeAvailable()}。");
    }

    /// <summary>
    /// 生成可用存储方式的清单文本。
    /// </summary>
    /// <returns>形如"Memory、FileSystem"的文本。</returns>
    private string DescribeAvailable()
    {
        return _candidates.Count == 0
            ? "（无）"
            : string.Join("、", _candidates.Select(candidate => candidate.Mode.ToString()));
    }
}
