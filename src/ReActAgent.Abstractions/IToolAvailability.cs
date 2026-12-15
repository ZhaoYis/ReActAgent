namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象工具的可用性声明。
/// </summary>
/// <remarks>
/// <para>部分工具只在特定配置下才应出现在模型可见的工具清单里：
/// Shell 工具默认关闭，搜索工具需要端点与域名白名单，任务状态工具需要任务登记表。</para>
/// <para>实现本接口的工具自行声明当前配置下的可用性，
/// 由工具注册表统一筛选——把判断留在工具内部，配置才不会在装配处与工具行为两处各写一遍。</para>
/// </remarks>
public interface IToolAvailability
{
    /// <summary>
    /// 获取工具当前是否可用。
    /// </summary>
    /// <remarks>
    /// 取值在进程生命周期内不变：注册表据此决定工具是否进入清单。
    /// </remarks>
    bool IsAvailable { get; }
}
