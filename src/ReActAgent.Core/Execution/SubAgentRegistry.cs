using System.Collections.Concurrent;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 内存实现的子代理注册表。
/// </summary>
public sealed class SubAgentRegistry : ISubAgentRegistry
{
    private readonly IReadOnlyDictionary<string, Func<IAgent>> _factories;
    private readonly IReadOnlyList<SubAgentInfo> _infos;
    private readonly ConcurrentDictionary<string, IAgent> _instances = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 使用给定的注册项初始化注册表。
    /// </summary>
    /// <param name="registrations">子代理注册项；名字重复时抛异常。</param>
    /// <exception cref="ArgumentNullException"><paramref name="registrations"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="ArgumentException">存在空名字或重复名字时抛出。</exception>
    public SubAgentRegistry(IEnumerable<SubAgentRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(registrations);

        var factories = new Dictionary<string, Func<IAgent>>(StringComparer.OrdinalIgnoreCase);
        var infos = new List<SubAgentInfo>();

        foreach (var registration in registrations)
        {
            ArgumentNullException.ThrowIfNull(registration);
            ArgumentException.ThrowIfNullOrWhiteSpace(registration.Name);

            if (registration.Factory is null)
            {
                throw new ArgumentException($"子代理 '{registration.Name}' 缺少实例工厂。", nameof(registrations));
            }

            if (!factories.TryAdd(registration.Name, registration.Factory))
            {
                throw new ArgumentException($"子代理名字重复：'{registration.Name}'。", nameof(registrations));
            }

            infos.Add(new SubAgentInfo(registration.Name, registration.Description ?? string.Empty));
        }

        _factories = factories;
        _infos = infos;
    }

    /// <summary>
    /// 获取可用子代理的名称与说明。
    /// </summary>
    /// <remarks>
    /// 说明会被拼进委派工具的描述，模型据此选择子代理；
    /// 注册表在构造后不可变，因此可以安全地重复读取。
    /// </remarks>
    public IReadOnlyList<SubAgentInfo> Agents => _infos;

    /// <summary>
    /// 按名字解析子代理。
    /// </summary>
    /// <param name="name">子代理名称；忽略大小写。</param>
    /// <returns>子代理实例；同一注册表内按名字缓存，首次解析时创建。</returns>
    /// <exception cref="Abstractions.Exceptions.ToolNotFoundException">
    /// 名字未登记时抛出。
    /// </exception>
    /// <remarks>
    /// 实例按名字缓存：一次请求内多次委派同一个子代理拿到的是同一个实例，
    /// 子代理内部的状态不会因为重复委派而丢失。
    /// </remarks>
    public IAgent Resolve(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!_factories.TryGetValue(name, out var factory))
        {
            throw new ToolNotFoundException($"未找到子代理 '{name}'。可用子代理：{DescribeAvailable()}。");
        }

        return _instances.GetOrAdd(
            name,
            _ => factory() ?? throw new ToolNotFoundException($"子代理 '{name}' 的工厂没有返回实例。"));
    }

    /// <summary>
    /// 生成可用子代理的清单文本。
    /// </summary>
    /// <returns>形如"a（说明）、b（说明）"的文本。</returns>
    public string DescribeAvailable() =>
        _infos.Count == 0
            ? "（无）"
            : string.Join("、", _infos.Select(i => $"{i.Name}（{i.Description}）"));
}
