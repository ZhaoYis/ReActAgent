using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Eval;

/// <summary>
/// 按用例集合跑批并打分。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只负责"跑 + 判"：模型调用、工具执行与终止判定都由
/// <see cref="IAgent"/> 负责，本类不重复实现任何推理逻辑。</para>
/// <para><b>失败语义：</b>单个用例抛出的异常被记入结果并继续跑下一条，
/// 一条用例的失败不应让整批评测中断。</para>
/// <para><b>线程安全：</b>本类无可变状态，允许并发调用。</para>
/// </remarks>
public sealed class EvalRunner
{
    private readonly IAgent _agent;

    /// <summary>
    /// 使用给定的 Agent 初始化运行器。
    /// </summary>
    /// <param name="agent">被评测的 Agent。</param>
    /// <exception cref="ArgumentNullException"><paramref name="agent"/> 为 <see langword="null"/> 时抛出。</exception>
    public EvalRunner(IAgent agent)
    {
        ArgumentNullException.ThrowIfNull(agent);

        _agent = agent;
    }

    /// <summary>
    /// 按给定用例集合跑批。
    /// </summary>
    /// <param name="cases">待评测的用例集合。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>每个用例的评测结果，顺序与输入一致。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cases"/> 为 <see langword="null"/> 时抛出。</exception>
    public async Task<IReadOnlyList<EvalResult>> RunAsync(
        IReadOnlyList<EvalCase> cases,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cases);

        var results = new List<EvalResult>(cases.Count);

        foreach (var evalCase in cases)
        {
            ct.ThrowIfCancellationRequested();

            results.Add(await RunCaseAsync(evalCase, ct).ConfigureAwait(false));
        }

        return results;
    }

    /// <summary>
    /// 跑单条用例。
    /// </summary>
    /// <param name="evalCase">待评测的用例。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>评测结果。</returns>
    private async Task<EvalResult> RunCaseAsync(EvalCase evalCase, CancellationToken ct)
    {
        try
        {
            var result = await _agent.RunAsync(evalCase.Input, ct).ConfigureAwait(false);

            var calledTools = result.Steps
                .Where(s => s.Phase == AgentStepPhase.Action && s.ToolName is not null)
                .Select(s => s.ToolName!)
                .ToArray();

            return EvalScorer.Score(evalCase, result.Content, calledTools, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return EvalScorer.Score(evalCase, string.Empty, [], ex.Message);
        }
    }
}
