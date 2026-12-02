using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象智能体灵魂的来源。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>返回 <see langword="null"/> 表示"当前没有灵魂"，
/// 调用方必须原样保留基础系统提示词，不得渲染任何灵魂内容。</para>
/// <para><b>线程安全：</b>实现必须允许被并发调用；
/// 灵魂属于系统级配置，实现应在启动期装载并缓存，运行期只读。</para>
/// <para><b>幂等：</b>同一时刻多次调用必须返回等价结果。</para>
/// <para><b>生命周期：</b>实现返回可变对象视为违约——调用方会长期持有该引用。</para>
/// </remarks>
public interface ISoulProvider
{
    /// <summary>
    /// 获取当前生效的灵魂。
    /// </summary>
    /// <returns>
    /// 当前灵魂；未启用或装载失败时返回 <see langword="null"/>。
    /// </returns>
    AgentSoul? Current();
}
