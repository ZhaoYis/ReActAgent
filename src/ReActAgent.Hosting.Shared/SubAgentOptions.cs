namespace ReActAgent.Hosting.Shared;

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
