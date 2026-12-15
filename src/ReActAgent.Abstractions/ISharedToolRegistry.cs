namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象可被子代理共享的工具来源。
/// </summary>
/// <remarks>
/// <para>委派与转交工具只对主代理可见：子代理若也持有委派能力，
/// 代理之间可以互相委派，成本将不再有上界。</para>
/// <para>本接口是标记接口——来源本身仍以 <see cref="ISubToolRegistry"/> 注册，
/// 子代理按本接口筛选出可以继承的来源。</para>
/// </remarks>
public interface ISharedToolRegistry : ISubToolRegistry
{
}
