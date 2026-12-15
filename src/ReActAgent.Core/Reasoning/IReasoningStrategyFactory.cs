namespace ReActAgent.Core.Reasoning;

/// <summary>
/// 抽象按推理模式挑选策略的工厂。
/// </summary>
/// <remarks>
/// <para>推理模式与策略的对应关系由策略自述（<see cref="IReasoningStrategy.Mode"/>），
/// 工厂只负责挑选与装饰，不关心具体有哪些策略。</para>
/// </remarks>
public interface IReasoningStrategyFactory
{
    /// <summary>
    /// 取出与给定推理模式匹配的策略。
    /// </summary>
    /// <param name="mode">目标推理模式；<see cref="ReActMode.Auto"/> 由工厂按模型能力择优。</param>
    /// <returns>与该模式匹配的策略，可能已套上规划与自检装饰。</returns>
    /// <exception cref="InvalidOperationException">
    /// 没有策略声明该模式时抛出。
    /// </exception>
    IReasoningStrategy Create(ReActMode mode);
}
