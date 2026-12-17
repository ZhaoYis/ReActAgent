using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core.Observability;

namespace ReActAgent.Hosting.Shared.Extensions;

/// <summary>
/// 提供轨迹输出目标的装配入口。
/// </summary>
internal static class TraceExtensions
{
    /// <summary>
    /// 注册轨迹输出目标。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">宿主差异点。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public static IServiceCollection AddTraceSink(
        this IServiceCollection services,
        IConfiguration configuration,
        HostServiceOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        // JSONL 写入器：容器负责释放文件句柄。
        services.TryAddSingleton<JsonlTraceSink>();

        // 文件输出以"贡献者"端口汇入：是否写出由写入器自身按配置判断。
        services.AddSingleton<ITraceSinkContributor>(
            provider => provider.GetRequiredService<JsonlTraceSink>());

        // 组合输出目标由容器构造：各贡献者都在容器里注册，
        // 装配处不再手工拼装列表。宿主若要输出到控制台，
        // 自行注册一个 ITraceSinkContributor 即可。
        // 以 TryAdd 登记：宿主若自行注册了 ITraceSink，则优先使用宿主的实现。
        services.TryAddSingleton<ITraceSink, CompositeTraceSink>();

        return services;
    }
}
