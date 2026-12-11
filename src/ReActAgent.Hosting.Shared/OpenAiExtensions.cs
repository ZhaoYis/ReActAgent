namespace ReActAgent.Hosting.Shared;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Core.Resilience;
using ReActAgent.OpenAI;
using ReActAgent.OpenAI.Extensions;

/// <summary>
/// 提供模型客户端的装配入口。
/// </summary>
/// <remarks>
/// <para><b>顺序约定：</b>先注册协议客户端，再用 <c>Replace</c> 覆盖模型客户端，
/// 保证容器里只留一个实现。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
internal static class OpenAiExtensions
{
    /// <summary>
    /// 注册模型客户端与故障转移包装。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">宿主差异点。</param>
    /// <exception cref="ArgumentNullException">任一必填参数为 <see langword="null"/> 时抛出。</exception>
    public static IServiceCollection AddOpenAiModelClient(
        this IServiceCollection services,
        IConfiguration configuration,
        HostServiceOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        services.AddOpenAiChatModel(model =>
        {
            BindOpenAiOptions(configuration, model);

            // 宿主的覆盖最后执行：命令行参数的优先级最高。
            options.ConfigureOpenAiOptions?.Invoke(model);
        });

        // 故障转移：主模型不可用时按顺序切换到备用模型。
        services.Replace(ServiceDescriptor.Singleton<IChatModel>(provider =>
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

        return services;
    }

    /// <summary>
    /// 绑定模型连接配置，并用环境变量覆盖连接三要素。
    /// </summary>
    /// <param name="configuration">配置根对象。</param>
    /// <param name="options">待绑定的协议配置。</param>
    /// <remarks>
    /// 环境变量优先于配置文件：密钥不入库，部署时由环境注入。
    /// </remarks>
    internal static void BindOpenAiOptions(IConfiguration configuration, OpenAiOptions options)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        configuration.GetSection(OpenAiOptions.SectionName).Bind(options);

        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var baseUrl = Environment.GetEnvironmentVariable("OPENAI_BASE_URL");
        var model = Environment.GetEnvironmentVariable("OPENAI_MODEL");

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            options.ApiKey = apiKey;
        }

        if (!string.IsNullOrWhiteSpace(baseUrl))
        {
            options.BaseUrl = baseUrl;
        }

        if (!string.IsNullOrWhiteSpace(model))
        {
            options.Model = model;
        }
    }
}
