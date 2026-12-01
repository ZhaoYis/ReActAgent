using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Cli;

/// <summary>
/// 基于控制台输入的人工确认器。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>有。会阻塞当前线程读取标准输入，直到用户给出答复。</para>
/// <para><b>使用前提：</b>只能在交互式终端中注册。
/// 输入被重定向时读取会立即返回空内容，判定结果不可预期；
/// 因此宿主在非交互环境下应继续使用默认的拒绝实现。</para>
/// <para><b>线程安全：</b>确认提示串行化：多个工具并行完成时，
/// 提示必须依次出现，否则用户无法判断自己在批准哪一次调用。</para>
/// </remarks>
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
