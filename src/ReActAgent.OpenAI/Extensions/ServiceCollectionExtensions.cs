using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;

namespace ReActAgent.OpenAI.Extensions;

/// <summary>
/// 提供 OpenAI 协议适配器的依赖注入装配入口。
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// 注册 OpenAI 兼容协议的模型客户端及其提供方。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">用于配置 <see cref="OpenAiOptions"/> 的委托。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// 注册后可通过 <see cref="IModelProvider"/> 解析提供方，
    /// 或直接注入 <see cref="Abstractions.IChatModel"/> 获取默认模型客户端。
    /// </remarks>
    public static IServiceCollection AddOpenAiChatModel(
        this IServiceCollection services,
        Action<OpenAiOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<OpenAiOptions>()
            .Configure(options => configure?.Invoke(options));

        services.AddHttpClient(OpenAiChatModel.HttpClientName, (provider, client) =>
        {
            OpenAiOptions options = provider.GetRequiredService<IOptions<OpenAiOptions>>().Value;
            client.Timeout = TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds));
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });

        services.AddSingleton<IModelProvider>(provider =>
        {
            var factory = provider.GetRequiredService<IHttpClientFactory>();
            var loggerFactory = provider.GetRequiredService<ILoggerFactory>();
            return new OpenAiModelProvider(factory, loggerFactory);
        });

        services.AddSingleton<IChatModel>(provider =>
        {
            var factory = provider.GetRequiredService<IHttpClientFactory>();
            OpenAiOptions options = provider.GetRequiredService<IOptions<OpenAiOptions>>().Value;
            ILogger<OpenAiChatModel> logger = provider.GetRequiredService<ILogger<OpenAiChatModel>>();
            return new OpenAiChatModel(factory.CreateClient(OpenAiChatModel.HttpClientName), options, logger);
        });

        return services;
    }
}
