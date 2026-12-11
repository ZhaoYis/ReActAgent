namespace ReActAgent.Hosting.Shared;

using ReActAgent.Abstractions;
using ReActAgent.Core;
using ReActAgent.Mcp;
using ReActAgent.OpenAI;

/// <summary>
/// 描述宿主与共用装配之间的差异点。
/// </summary>
/// <remarks>
/// <para><b>为什么用选项对象而不是多个重载：</b>宿主之间的差异会持续增加，
/// 每加一项就多一个公开参数，装配入口会持续膨胀。</para>
/// <para><b>边界：</b>本类型只承载"由宿主自己决定"的部分；
/// 公共部分（工具来源、记忆、护栏、配置段绑定）由共用装配统一负责。</para>
/// <para><b>线程安全：</b>本类型在装配期使用一次，之后不再修改。</para>
/// </remarks>
public sealed class HostCompositionOptions
{
    /// <summary>
    /// 获取或设置 MCP 工具注册表。
    /// </summary>
    /// <remarks>
    /// <para>为 <see langword="null"/> 时不接入 MCP 工具来源。</para>
    /// <para>注册表由宿主创建并持有：工具发现需要先建立连接，
    /// 而容器解析是同步的，注册表无法在容器内构造。</para>
    /// </remarks>
    public McpToolRegistry? McpRegistry { get; set; }

    /// <summary>
    /// 获取或设置宿主对 Agent 运行参数的额外覆盖。
    /// </summary>
    /// <remarks>
    /// 在配置文件绑定之后执行：命令行参数的优先级高于配置文件。
    /// </remarks>
    public Action<AgentOptions>? ConfigureAgentOptions { get; set; }

    /// <summary>
    /// 获取或设置宿主对模型连接参数的额外覆盖。
    /// </summary>
    /// <remarks>
    /// 在配置文件与环境变量之后执行：命令行参数的优先级最高。
    /// </remarks>
    public Action<OpenAiOptions>? ConfigureOpenAiOptions { get; set; }

    /// <summary>
    /// 获取或设置宿主提供的控制台轨迹输出目标。
    /// </summary>
    /// <remarks>
    /// 为 <see langword="null"/> 时不产生控制台轨迹输出。
    /// 仅当 <c>Tracing:Console</c> 为 <see langword="true"/> 时才会被接入。
    /// </remarks>
    public ITraceSink? ConsoleTraceSink { get; set; }

    /// <summary>
    /// 获取或设置宿主提供的人工确认器。
    /// </summary>
    /// <remarks>
    /// 为 <see langword="null"/> 时沿用默认实现（一律拒绝）：
    /// 审批能力缺失不应等于默认放行。
    /// </remarks>
    public IConfirmationProvider? ConfirmationProvider { get; set; }
}
