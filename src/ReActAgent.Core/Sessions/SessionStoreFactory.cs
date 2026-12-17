using Microsoft.Extensions.Logging;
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
    private readonly IOptions<SessionOptions> _options;
    private readonly IChatModel? _model;
    private readonly ITraceSink? _trace;
    private readonly IRequestTraceSink? _requestTrace;
    private readonly ILogger<SummarizingSessionStore>? _logger;

    /// <summary>
    /// 使用容器提供的候选实现初始化工厂。
    /// </summary>
    /// <param name="candidates">
    /// 候选实现集合；每个实现自述其存储方式。
    /// </param>
    /// <param name="options">会话配置；提供压缩阈值与保留条数。</param>
    /// <param name="model">模型客户端；没有它就没有滚动摘要能力。</param>
    /// <param name="trace">可选的轨迹输出目标；用于记录摘要内容以便复核。</param>
    /// <param name="requestTrace">
    /// 可选的请求级轨迹出口；提供后摘要事件写入该出口。
    /// 该出口自身会转发到全局出口，因此全局轨迹不会漏记、也不会重复记录。
    /// </param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="candidates"/> 或 <paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 候选实现必须由组合根显式给出，不能直接依赖容器里的
    /// <see cref="ISessionStore"/> 集合：那个集合里还包含"生效的存储"本身，
    /// 而它又依赖本工厂——枚举会形成循环依赖。
    /// </remarks>
    public SessionStoreFactory(
        IEnumerable<ISessionStore> candidates,
        IOptions<SessionOptions> options,
        IChatModel? model = null,
        ITraceSink? trace = null,
        ILogger<SummarizingSessionStore>? logger = null,
        IRequestTraceSink? requestTrace = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(options);

        _candidates = candidates.Where(candidate => true).ToArray();
        _options = options;
        _model = model;
        _trace = trace;
        _logger = logger;
        _requestTrace = requestTrace;
    }

    /// <summary>
    /// 取出与给定存储方式匹配的实现。
    /// </summary>
    /// <param name="mode">目标存储方式。</param>
    /// <returns>
    /// 与该方式匹配的存储实现；开启滚动摘要且有模型客户端时，外面还套一层摘要装饰器。
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// 没有实现声明该存储方式时抛出。
    /// </exception>
    public ISessionStore Create(SessionStorageMode mode)
    {
        var inner = _candidates.FirstOrDefault(candidate => candidate.Mode == mode)
            ?? throw new InvalidOperationException(
                $"没有注册存储方式 {mode} 对应的会话存储。可用方式：{DescribeAvailable()}。");

        var options = _options.Value;

        if (options.SummarizeAfterMessages <= 0 || _model is null)
        {
            // 没有摘要能力时保持原样的存储：滚动摘要要额外消耗一次模型调用。
            return inner;
        }

        return new SummarizingSessionStore(
            inner,
            new ModelMessageSummarizer(_model, _options),
            _options,
            _requestTrace ?? _trace,
            _logger);
    }

    /// <summary>
    /// 生成可用存储方式的清单文本。
    /// </summary>
    /// <returns>形如"Memory、FileSystem"的文本。</returns>
    private string DescribeAvailable() =>
        _candidates.Count == 0
            ? "（无）"
            : string.Join("、", _candidates.Select(candidate => candidate.Mode.ToString()));
}
