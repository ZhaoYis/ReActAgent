namespace ReActAgent.Cli;

/// <summary>
/// 配置可被委派的子代理。
/// </summary>
/// <remarks>
/// 对应配置文件的 <c>SubAgents</c> 段（数组）。每个条目描述一个子代理：
/// 名称、职责说明与系统提示词。子代理实例在首次被委派时才创建。
/// </remarks>
public sealed class SubAgentOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "SubAgents";
}

/// <summary>
/// 描述一个子代理的配置项。
/// </summary>
public sealed class SubAgentConfig
{
    /// <summary>
    /// 获取或设置子代理名称，全局唯一。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置子代理的职责说明。
    /// </summary>
    /// <remarks>
    /// 说明会拼进委派工具的描述，模型据此选择合适的子代理——
    /// 写得越具体，委派越准确。
    /// </remarks>
    public string? Description { get; set; }

    /// <summary>
    /// 获取或设置子代理的系统提示词。
    /// </summary>
    /// <remarks>
    /// 留空表示沿用主 Agent 的提示词模板。
    /// </remarks>
    public string? SystemPrompt { get; set; }
}
