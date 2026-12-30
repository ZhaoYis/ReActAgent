namespace ReActAgent.Core.Observability;

/// <summary>
/// 配置模型 token 单价，用于把 token 用量换算成费用。
/// </summary>
public sealed class PricingOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Pricing";

    /// <summary>
    /// 获取模型单价表，键为模型标识，值为该模型的输入与输出单价。
    /// </summary>
    public IDictionary<string, ModelPrice> Prices { get; } =
        new Dictionary<string, ModelPrice>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// 描述某个模型的 token 单价。
/// </summary>
public sealed record ModelPrice
{
    /// <summary>
    /// 获取输入（提示词）token 的单价，单位为美元/百万 token。
    /// </summary>
    public decimal InputPerMillion { get; set; }

    /// <summary>
    /// 获取输出（补全）token 的单价，单位为美元/百万 token。
    /// </summary>
    public decimal OutputPerMillion { get; set; }
}
