using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.OpenAI;

/// <summary>
/// OpenAI 兼容协议的模型提供方实现。
/// </summary>
/// <remarks>
/// 该提供方产出的模型均支持流式输出；是否支持原生工具调用由调用画像决定：
/// 不同服务对 function calling 的支持程度不一，因此通过
/// <see cref="ModelProfile"/> 上的能力声明来表达。
/// </remarks>
public sealed class OpenAiModelProvider : IModelProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// 使用给定的 HTTP 客户端工厂与日志工厂初始化提供方。
    /// </summary>
    /// <param name="httpClientFactory">用于创建 HTTP 客户端的工厂。</param>
    /// <param name="loggerFactory">用于创建日志记录器的工厂。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public OpenAiModelProvider(IHttpClientFactory httpClientFactory, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _httpClientFactory = httpClientFactory;
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// 获取提供方名称，用于配置选择与日志标识。
    /// </summary>
    public string Name => "openai";

    /// <summary>
    /// 获取该提供方产出的模型是否支持流式输出。
    /// </summary>
    public bool SupportsStreaming => true;

    /// <summary>
    /// 获取该提供方产出的模型是否支持原生工具调用。
    /// </summary>
    /// <remarks>
    /// OpenAI 官方与主流兼容服务均支持 function calling，此处恒为 <see langword="true"/>。
    /// </remarks>
    public bool SupportsNativeToolCalls => true;

    /// <summary>
    /// 按调用画像创建一个模型客户端实例。
    /// </summary>
    /// <param name="profile">调用画像，包含模型名、地址与凭据等。</param>
    /// <returns>可用于发起补全调用的模型客户端。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="profile"/> 为 <see langword="null"/> 时抛出。</exception>
    public IChatModel CreateChatModel(ModelProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var options = new OpenAiOptions
        {
            BaseUrl = string.IsNullOrWhiteSpace(profile.BaseUrl) ? "https://api.openai.com/v1" : profile.BaseUrl,
            ApiKey = profile.ApiKey,
            Model = profile.Model,
            Temperature = profile.Temperature,
            MaxTokens = profile.MaxTokens,
        };

        foreach (var (name, value) in profile.ExtraHeaders)
        {
            options.ExtraHeaders[name] = value;
        }

        var logger = _loggerFactory.CreateLogger<OpenAiChatModel>();
        return new OpenAiChatModel(
            _httpClientFactory.CreateClient(OpenAiChatModel.HttpClientName),
            options,
            logger);
    }
}
