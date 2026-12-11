using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Cli;

/// <summary>
/// 基于控制台输入的人工确认器。
/// </summary>
public sealed class ConsoleConfirmationProvider : IConfirmationProvider
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// 询问是否允许执行指定的工具调用。
    /// </summary>
    /// <param name="call">待确认的工具调用，包含工具名与完整参数。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的确认。</param>
    /// <returns>用户明确同意时返回 <see langword="true"/>。</returns>
    public async Task<bool> ConfirmAsync(ToolCall call, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            // 参数必须完整展示：用户要判断的是"这一次调用会做什么"，
            // 只给工具名等于让用户盲签。
            Console.WriteLine();
            Console.WriteLine($"── 需要确认：工具 {call.FunctionName} ──");
            Console.WriteLine($"参数：{call.ArgumentsJson}");
            Console.Write("是否允许执行？(y/N) ");

            var answer = Console.ReadLine();

            return answer?.Trim() is "y" or "Y" or "yes" or "Yes";
        }
        finally
        {
            _gate.Release();
        }
    }
}
