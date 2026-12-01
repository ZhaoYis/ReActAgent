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

    /// <summary>
    /// 注册基于 OpenAI 协议的向量化实现。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">用于配置 <see cref="OpenAiEmbeddingOptions"/> 的委托；模型名需指向嵌入模型。</param>
    /// <returns>同一服务集合，便于链式调用。</returns>
    /// <remarks>
    /// <para>默认不注册：绝大多数宿主不需要向量化，
    /// 多注册一个 HTTP 依赖没有意义。</para>
    /// <para>本方法不提供检索能力——文档切分、向量存储与相似度检索各有独立抽象，
    /// 不应混进"向量化"这一个端口里。</para>
    /// </remarks>
    public static IServiceCollection AddOpenAiEmbeddingModel(
        this IServiceCollection services,
        Action<OpenAiEmbeddingOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        // 使用独立的配置类型：与聊天模型共用一份配置会让后装配的一方覆盖先装配的一方。
        services.AddOptions<OpenAiEmbeddingOptions>()
            .Configure(options => configure?.Invoke(options));

        services.AddHttpClient(OpenAiEmbeddingModel.HttpClientName, (provider, client) =>
        {
            OpenAiEmbeddingOptions options = provider.GetRequiredService<IOptions<OpenAiEmbeddingOptions>>().Value;
            client.Timeout = TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds));
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });

        services.AddSingleton<IEmbeddingModel>(provider =>
        {
            var factory = provider.GetRequiredService<IHttpClientFactory>();
            OpenAiEmbeddingOptions options = provider.GetRequiredService<IOptions<OpenAiEmbeddingOptions>>().Value;
            ILogger<OpenAiEmbeddingModel> logger = provider.GetRequiredService<ILogger<OpenAiEmbeddingModel>>();
            return new OpenAiEmbeddingModel(
                factory.CreateClient(OpenAiEmbeddingModel.HttpClientName),
                options,
                logger);
        });

        return services;
    }
}
