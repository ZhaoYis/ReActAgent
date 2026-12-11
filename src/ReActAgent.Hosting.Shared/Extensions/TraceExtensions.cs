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

        // JSONL 写入器用工厂注册，容器才能在退出时关闭文件句柄。
        services.TryAddSingleton<JsonlTraceSink>(provider =>
        {
            var tracing = provider.GetRequiredService<IOptions<TracingOptions>>().Value;

            if (string.IsNullOrWhiteSpace(tracing.JsonlPath))
            {
                throw new InvalidOperationException("未配置 Tracing:JsonlPath，无法创建 JSONL 轨迹写入器。");
            }

            return new JsonlTraceSink(tracing.JsonlPath, tracing);
        });

        services.Replace(ServiceDescriptor.Singleton<ITraceSink>(provider =>
        {
            var tracing = provider.GetRequiredService<IOptions<TracingOptions>>().Value;
            var sinks = new List<ITraceSink>();

            if (tracing.Console && options.ConsoleTraceSink is not null)
            {
                sinks.Add(options.ConsoleTraceSink);
            }

            if (!string.IsNullOrWhiteSpace(tracing.JsonlPath))
            {
                sinks.Add(provider.GetRequiredService<JsonlTraceSink>());
            }

            return sinks.Count == 0
                ? NullTraceSink.Instance
                : new CompositeTraceSink(sinks);
        }));

        return services;
    }
}
