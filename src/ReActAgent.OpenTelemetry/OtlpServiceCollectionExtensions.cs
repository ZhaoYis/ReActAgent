using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;

namespace ReActAgent.OpenTelemetry;

/// <summary>
/// 提供 OTLP 导出能力的装配入口。
/// </summary>
public static class OtlpServiceCollectionExtensions
{
    /// <summary>
    /// 注册 OTLP 轨迹导出。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">用于配置 <see cref="OtlpTraceOptions"/> 的委托。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// <para>默认不注册实现：导出依赖外部后端，
    /// 不应因为装了库就自动把轨迹发出去。</para>
    /// <para>启用后可通过 <see cref="ITraceSink"/> 解析导出目标；
    /// 宿主也可以把它与其它输出目标组合成 <c>CompositeTraceSink</c>。</para>
    /// </remarks>
    public static IServiceCollection AddOtlpTraceExport(
        this IServiceCollection services,
        Action<OtlpTraceOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<OtlpTraceOptions>()
            .Configure(options => configure?.Invoke(options));

        services.TryAddSingleton<OtlpTraceSink>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<OtlpTraceOptions>>().Value;
            var factory = provider.GetRequiredService<IHttpClientFactory>();
            var logger = provider.GetService<ILogger<OtlpTraceSink>>();

            return new OtlpTraceSink(
                factory.CreateClient(OtlpTraceSink.HttpClientName),
                options,
                logger: logger);
        });

        return services;
    }
}
