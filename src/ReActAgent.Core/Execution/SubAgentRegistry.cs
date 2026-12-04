using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 内存实现的子代理注册表。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只做名字到实例的映射，不做编排、不做生命周期管理。</para>
/// <para><b>延迟创建：</b>子代理实例在第一次被解析时才创建，
/// 因此宿主可以在容器构建完成后才装配子代理所需的依赖。</para>
/// <para><b>线程安全：</b>注册表在构造后不可变，允许并发读取；
/// 子代理自身的并发安全由其实现保证。</para>
/// </remarks>
public sealed class SubAgentRegistry : ISubAgentRegistry
{
    private readonly IServiceProvider _provider;
    private readonly IReadOnlyDictionary<string, Func<IServiceProvider, IAgent>> _factories;
    private readonly IReadOnlyList<SubAgentInfo> _infos;

    /// <summary>
    /// 使用给定的注册项初始化注册表。
    /// </summary>
    /// <param name="provider">创建子代理实例时使用的服务提供者。</param>
    /// <param name="registrations">子代理注册项；名字重复时抛异常。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="ArgumentException">存在空名字或重复名字时抛出。</exception>
    public SubAgentRegistry(IServiceProvider provider, IEnumerable<SubAgentRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(registrations);

        _provider = provider;

        var factories = new Dictionary<string, Func<IServiceProvider, IAgent>>(StringComparer.OrdinalIgnoreCase);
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
    /// <returns>子代理实例；首次解析时才创建。</returns>
    /// <exception cref="Abstractions.Exceptions.ToolNotFoundException">
    /// 名字未登记时抛出。
    /// </exception>
    public IAgent Resolve(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!_factories.TryGetValue(name, out var factory))
        {
            throw new ToolNotFoundException($"未找到子代理 '{name}'。可用子代理：{DescribeAvailable()}。");
        }

        return factory(_provider)
            ?? throw new ToolNotFoundException($"子代理 '{name}' 的工厂没有返回实例。");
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
