namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Core.Resilience;
using ReActAgent.OpenAI;
using ReActAgent.OpenAI.Extensions;

/// <summary>
/// 装配模型客户端。
/// </summary>
/// <remarks>
/// <para><b>顺序约定：</b>先注册协议客户端，再用 <c>Replace</c> 覆盖模型客户端，
/// 保证容器里只留一个实现——用 <c>TryAdd</c> 时先注册者胜，
/// 装配顺序一变就会静默退回不带故障转移的版本。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
internal static class OpenAiComposition
{
    /// <summary>
    /// 注册模型客户端与故障转移包装。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">宿主差异点。</param>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public static void Add(
        IServiceCollection services,
        IConfiguration configuration,
        HostCompositionOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        services.AddOpenAiChatModel(model =>
        {
            HostComposition.BindOpenAiOptions(configuration, model);

            // 宿主的覆盖最后执行：命令行参数的优先级最高。
            options.ConfigureOpenAiOptions?.Invoke(model);
        });

        // 故障转移：主模型不可用时按顺序切换到备用模型。
        services.Replace(ServiceDescriptor.Singleton<Abstractions.IChatModel>(provider =>
        {
            var models = OpenAiModelClientFactory.CreateModels(
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<IOptions<OpenAiOptions>>().Value,
                provider.GetRequiredService<ILoggerFactory>());

            if (models.Count == 1)
            {
                return models[0];
            }

            return new FallbackChatModel(models, provider.GetService<ILogger<FallbackChatModel>>());
        }));
    }
}
