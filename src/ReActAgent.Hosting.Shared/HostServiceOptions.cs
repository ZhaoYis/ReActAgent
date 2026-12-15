namespace ReActAgent.Hosting.Shared;

using ReActAgent.Core;
using ReActAgent.OpenAI;

/// <summary>
/// 描述宿主与共用装配之间的差异点。
/// </summary>
/// <remarks>
/// 本类型只承载**配置覆盖**，不承载已构造的服务实例：
/// 实例一律由宿主自己注册进容器，组合根不再接收容器外造好的对象。
/// </remarks>
public sealed class HostServiceOptions
{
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
}
