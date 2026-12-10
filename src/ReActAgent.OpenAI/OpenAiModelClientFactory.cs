using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;

namespace ReActAgent.OpenAI;

/// <summary>
/// 按配置创建 OpenAI 协议兼容的模型客户端。
/// </summary>
/// <remarks>
/// <para><b>为什么单独成类：</b>故障转移需要把配置里的备用项展开成一批客户端。
/// 这段逻辑与宿主无关——留在各宿主的装配入口里会复制多份，
/// 迟早出现两份行为不一致。</para>
/// <para><b>职责边界：</b>本类型只负责"配置 → 客户端列表"，
/// 不负责把多个客户端组合成故障转移模型；组合方式由宿主持有的策略决定。</para>
/// <para><b>线程安全：</b>本类型无可变状态，允许并发调用。</para>
/// </remarks>
public static class OpenAiModelClientFactory
{
    /// <summary>
    /// 按配置创建模型客户端列表：首个为主模型，其余为备用模型。
    /// </summary>
    /// <param name="httpClientFactory">HTTP 客户端工厂。</param>
    /// <param name="options">协议配置，含备用项清单。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <returns>至少含一个客户端的列表，顺序即故障转移优先级。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public static IReadOnlyList<IChatModel> CreateModels(
        IHttpClientFactory httpClientFactory,
        OpenAiOptions options,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        var models = new List<IChatModel>
        {
            new OpenAiChatModel(
                httpClientFactory.CreateClient(OpenAiChatModel.HttpClientName),
                options,
                loggerFactory.CreateLogger<OpenAiChatModel>()),
        };

        foreach (var fallback in options.Fallbacks)
        {
            models.Add(new OpenAiChatModel(
                httpClientFactory.CreateClient(OpenAiChatModel.HttpClientName),
                CreateFallbackOptions(options, fallback),
                loggerFactory.CreateLogger<OpenAiChatModel>()));
        }

        return models;
    }

    /// <summary>
    /// 由主配置与单个备用项合成备用模型的配置。
    /// </summary>
    /// <param name="primary">主模型配置。</param>
    /// <param name="fallback">备用项配置。</param>
    /// <returns>备用模型的独立配置副本。</returns>
    /// <remarks>
    /// 备用项只覆盖连接三要素（地址、凭据、模型名），其余参数沿用主配置：
    /// 逐字段手抄每加一个参数就会漏一个，新增项会静默不生效。
    /// </remarks>
    internal static OpenAiOptions CreateFallbackOptions(OpenAiOptions primary, OpenAiFallbackOptions fallback)
    {
        var options = new OpenAiOptions
        {
            BaseUrl = fallback.BaseUrl,
            ApiKey = string.IsNullOrWhiteSpace(fallback.ApiKey) ? primary.ApiKey : fallback.ApiKey,
            Model = fallback.Model,
            TimeoutSeconds = primary.TimeoutSeconds,
            Temperature = primary.Temperature,
            MaxTokens = primary.MaxTokens,
            IncludeUsageInStream = primary.IncludeUsageInStream,
        };

        foreach (var header in primary.ExtraHeaders)
        {
            options.ExtraHeaders[header.Key] = header.Value;
        }

        return options;
    }
}
