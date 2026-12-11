namespace ReActAgent.Abstractions;

using ReActAgent.Abstractions.Models;

/// <summary>
/// 抽象"是否允许执行某次工具调用"的人工确认能力。
/// </summary>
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
