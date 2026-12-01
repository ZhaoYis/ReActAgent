namespace ReActAgent.Core.Observability;

/// <summary>
/// 配置模型 token 单价，用于把 token 用量换算成费用。
/// </summary>
/// <remarks>
/// <para>对应配置文件的 <c>Pricing</c> 段。单价随厂商调整而变化，
/// 因此表内的数值只能作为估算参考，精确成本以服务商账单为准。</para>
/// <para>配置里的条目优先于内置默认值：内置表只覆盖常见模型，
/// 未列出的模型返回"未知"，不做猜测。</para>
/// </remarks>
public sealed class PricingOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Pricing";

    /// <summary>
    /// 获取模型单价表，键为模型标识，值为该模型的输入与输出单价。
    /// </summary>
    public IDictionary<string, ModelPrice> Prices { get; } = new Dictionary<string, ModelPrice>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// 描述某个模型的 token 单价。
/// </summary>
/// <remarks>
/// 单价以"每百万 token 的美元价格"表示：与厂商计费口径一致，
/// 也避免小数位过少造成的估算误差。
/// </remarks>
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
