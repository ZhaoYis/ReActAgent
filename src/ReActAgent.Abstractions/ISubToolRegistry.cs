using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象可汇入组合注册表的工具来源。
/// </summary>
/// <remarks>
/// <para>组合注册表（<c>CompositeToolRegistry</c>）本身也是 <see cref="IToolRegistry"/>：
/// 若子注册表与组合结果注册为同一服务类型，组合层会把自己当成子来源，形成循环依赖。
/// 本接口把"来源"与"对外暴露的注册表"分成两个服务类型，使组合层可以由容器直接构造。</para>
/// </remarks>
public interface ISubToolRegistry : IToolRegistry
{
}
