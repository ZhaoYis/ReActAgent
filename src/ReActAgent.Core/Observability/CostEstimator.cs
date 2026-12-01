using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把 token 用量换算成估算费用。
/// </summary>
/// <remarks>
/// <para>本实现只做估算：单价表来自配置或内置默认值，
/// 厂商计费规则（阶梯价、缓存命中折扣、批处理折扣）并未纳入，
/// 因此结果只能用于量级判断，不能当作账单。</para>
/// <para>查不到单价时返回 <see langword="null"/> 而不是 0：
/// "免费"与"未知"是两件完全不同的事，混为一谈会让成本报告失去意义。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public sealed class CostEstimator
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
    /// 使用给定的单价表初始化估算器。
    /// </summary>
    /// <param name="prices">模型单价表；键为模型标识。</param>
    /// <exception cref="ArgumentNullException"><paramref name="prices"/> 为 <see langword="null"/> 时抛出。</exception>
    public CostEstimator(IReadOnlyDictionary<string, ModelPrice> prices)
    {
        ArgumentNullException.ThrowIfNull(prices);

        _prices = prices;
    }

    /// <summary>
    /// 使用内置默认单价表初始化估算器。
    /// </summary>
    /// <remarks>
    /// 内置表覆盖常见模型，价格为公开档位的量级参考值，
    /// 随时可能过时；需要准确口径时应在配置中覆盖。
    /// </remarks>
    public CostEstimator()
        : this(CreateDefaultPrices())
    {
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
    private static Dictionary<string, ModelPrice> CreateDefaultPrices() =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["gpt-4o"] = new ModelPrice { InputPerMillion = 2.50m, OutputPerMillion = 10.00m },
            ["gpt-4o-mini"] = new ModelPrice { InputPerMillion = 0.15m, OutputPerMillion = 0.60m },
            ["gpt-4.1"] = new ModelPrice { InputPerMillion = 2.00m, OutputPerMillion = 8.00m },
            ["gpt-4.1-mini"] = new ModelPrice { InputPerMillion = 0.40m, OutputPerMillion = 1.60m },
            ["o3-mini"] = new ModelPrice { InputPerMillion = 1.10m, OutputPerMillion = 4.40m },
        };
}
