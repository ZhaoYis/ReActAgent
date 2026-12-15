namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象按存储方式挑选会话存储的工厂。
/// </summary>
/// <remarks>
/// <para>候选实现由容器提供：新增一种存储方式只需实现
/// <see cref="ISessionStore"/> 并声明自己的 <see cref="ISessionStore.Mode"/>，
/// 工厂无需改动。</para>
/// </remarks>
public interface ISessionStoreFactory
{
    /// <summary>
    /// 取出与给定存储方式匹配的实现。
    /// </summary>
    /// <param name="mode">目标存储方式。</param>
    /// <returns>与该方式匹配的存储实现。</returns>
    /// <exception cref="InvalidOperationException">
    /// 没有实现声明该存储方式时抛出。
    /// </exception>
    ISessionStore Create(SessionStorageMode mode);
}
