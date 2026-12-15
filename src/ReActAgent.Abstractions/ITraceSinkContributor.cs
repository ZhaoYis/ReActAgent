namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象可汇入组合轨迹输出目标的单个来源。
/// </summary>
/// <remarks>
/// <para>组合轨迹输出目标（<c>CompositeTraceSink</c>）本身也是 <see cref="ITraceSink"/>：
/// 若各来源与组合结果注册为同一服务类型，组合层会把自己当成来源，形成循环依赖。
/// 本接口把"来源"与"对外暴露的输出目标"分成两个服务类型，使组合层可以由容器直接构造。</para>
/// </remarks>
public interface ITraceSinkContributor : ITraceSink
{
    /// <summary>
    /// 获取该来源当前是否启用。
    /// </summary>
    /// <remarks>
    /// 由来源自己判断：是否输出到控制台、是否写文件都属于来源的配置，
    /// 组合层只负责按此取舍，不必知道每种来源的开关含义。
    /// </remarks>
    bool IsEnabled { get; }
}
