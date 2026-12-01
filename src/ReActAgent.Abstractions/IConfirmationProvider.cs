namespace ReActAgent.Abstractions;

using ReActAgent.Abstractions.Models;

/// <summary>
/// 抽象"是否允许执行某次工具调用"的人工确认能力。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>本接口只回答"允许/拒绝"，不负责展示 UI、不负责记住授权。</para>
/// <para><b>契约：</b>实现必须在返回前把关键信息（工具名与完整参数）展示给决策者，
/// 否则调用方无法判断这次调用是否安全。</para>
/// <para><b>幂等性：</b>不幂等——同一次调用重复询问可能得到不同答案。</para>
/// <para><b>线程安全：</b>实现必须允许并发调用；
/// 交互式实现应自行串行化，避免多个确认提示互相穿插。</para>
/// <para><b>失败语义：</b>返回 <see langword="false"/> 表示拒绝；
/// 实现不应抛出异常表示拒绝。</para>
/// </remarks>
public interface IConfirmationProvider
{
    /// <summary>
    /// 询问是否允许执行指定的工具调用。
    /// </summary>
    /// <param name="call">待确认的工具调用，包含工具名与完整参数。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的确认。</param>
    /// <returns>允许执行返回 <see langword="true"/>；拒绝或超时返回 <see langword="false"/>。</returns>
    Task<bool> ConfirmAsync(ToolCall call, CancellationToken ct = default);
}
