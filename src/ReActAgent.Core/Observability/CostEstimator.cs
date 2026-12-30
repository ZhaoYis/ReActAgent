using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把 token 用量换算成估算费用。
/// </summary>
public sealed class CostEstimator : ICostEstimator
{
    /// <summary>
    /// 一百万 token 的换算基数。
    /// </summary>
    private const decimal TokensPerUnit = 1_000_000m;

    private readonly IReadOnlyDictionary<string, ModelPrice> _prices;

    /// <summary>
    /// 获取当前生效的单价表。
    /// </summary>
    /// <remarks>
    /// 只读暴露，供宿主在装配时把内置表与自定义表合并。
    /// </remarks>
    public IReadOnlyDictionary<string, ModelPrice> Prices => _prices;

    /// <summary>
    /// 由配置的单价表初始化估算器，配置项覆盖内置默认值。
    /// </summary>
    /// <param name="options">单价配置；配置中未出现的模型沿用内置默认值。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 内置表覆盖常见模型，价格为公开档位的量级参考值，
    /// 随时可能过时；需要准确口径时应在配置中覆盖。
    /// </remarks>
    public CostEstimator(IOptions<PricingOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var prices = CreateDefaultPrices();

        foreach (var (name, price) in options.Value.Prices)
        {
            prices[name] = price;
        }

        _prices = prices;
    }

    /// <summary>
    /// 估算一次执行的费用。
    /// </summary>
    /// <param name="usage">token 用量。</param>
    /// <param name="modelName">模型标识；为空或未知时返回 <see langword="null"/>。</param>
    /// <returns>估算费用（美元）；无法估算时返回 <see langword="null"/>。</returns>
    public decimal? Estimate(TokenUsage? usage, string? modelName)
    {
        if (usage is null || string.IsNullOrWhiteSpace(modelName))
        {
            return null;
        }

        var price = FindPrice(modelName);

        if (price is null)
        {
            return null;
        }

        var input = usage.PromptTokens / TokensPerUnit * price.InputPerMillion;
        var output = usage.CompletionTokens / TokensPerUnit * price.OutputPerMillion;

        return Math.Round(input + output, 6);
    }

    /// <summary>
    /// 按模型标识查找单价。
    /// </summary>
    /// <param name="modelName">模型标识。</param>
    /// <returns>匹配到的单价；找不到时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 先精确匹配，再做前缀匹配：
    /// 服务商常返回带日期后缀的模型标识（形如 <c>gpt-4o-2024-08-06</c>），
    /// 前缀匹配能让这类标识复用基础模型的价格。
    /// </remarks>
    private ModelPrice? FindPrice(string modelName)
    {
        if (_prices.TryGetValue(modelName, out var exact))
        {
            return exact;
        }

        foreach (var (name, price) in _prices)
        {
            if (modelName.StartsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                return price;
            }
        }

        return null;
    }

    /// <summary>
    /// 构造内置的默认单价表。
    /// </summary>
    /// <returns>单价表。</returns>
    private static Dictionary<string, ModelPrice> CreateDefaultPrices()
    {
        return new Dictionary<string, ModelPrice>(StringComparer.OrdinalIgnoreCase)
        {
            ["gpt-4o"] = new ModelPrice { InputPerMillion = 2.50m, OutputPerMillion = 10.00m },
            ["gpt-4o-mini"] = new ModelPrice { InputPerMillion = 0.15m, OutputPerMillion = 0.60m },
            ["gpt-4.1"] = new ModelPrice { InputPerMillion = 2.00m, OutputPerMillion = 8.00m },
            ["gpt-4.1-mini"] = new ModelPrice { InputPerMillion = 0.40m, OutputPerMillion = 1.60m },
            ["o3-mini"] = new ModelPrice { InputPerMillion = 1.10m, OutputPerMillion = 4.40m }
        };
    }
}
