namespace ReActAgent.Eval;

/// <summary>
/// 对一次评测结果做期望检查。
/// </summary>
/// <remarks>
/// <para><b>判定口径：</b>所有期望同时生效，任一不满足即判定失败。
/// 失败原因逐条列出，便于定位是哪一项期望没达成。</para>
/// <para><b>工具序列：</b>按顺序精确比较——顺序变了通常意味着 Agent 的执行路径变了，
/// 这类变化往往正是回归的来源。</para>
/// <para><b>线程安全：</b>本类型不可变，静态方法无状态。</para>
/// </remarks>
public static class EvalScorer
{
    /// <summary>
    /// 对评测结果打分。
    /// </summary>
    /// <param name="evalCase">被评测的用例。</param>
    /// <param name="answer">模型给出的最终答案。</param>
    /// <param name="calledTools">实际执行的工具名序列。</param>
    /// <param name="error">执行过程中的异常说明；正常完成时为 <see langword="null"/>。</param>
    /// <returns>评测结果。</returns>
    public static EvalResult Score(EvalCase evalCase, string answer, IReadOnlyList<string> calledTools, string? error)
    {
        ArgumentNullException.ThrowIfNull(evalCase);
        ArgumentNullException.ThrowIfNull(calledTools);

        var failures = new List<string>();

        if (!string.IsNullOrWhiteSpace(error))
        {
            failures.Add($"执行失败：{error}");
        }

        if (evalCase.RequireNonEmptyAnswer && string.IsNullOrWhiteSpace(answer))
        {
            failures.Add("最终答案为空。");
        }

        if (evalCase.ExpectContains is { } contains && !answer.Contains(contains, StringComparison.Ordinal))
        {
            failures.Add($"最终答案不包含期望文本'{contains}'。");
        }

        if (evalCase.ExpectExact is { } exact && !string.Equals(answer.Trim(), exact, StringComparison.Ordinal))
        {
            failures.Add($"最终答案与期望文本不一致：期望'{exact}'，实际'{answer}'。");
        }

        if (evalCase.ExpectTools.Count > 0 && !ToolsMatch(evalCase.ExpectTools, calledTools))
        {
            failures.Add(
                $"工具调用序列不符：期望[{string.Join(", ", evalCase.ExpectTools)}]，"
                + $"实际[{string.Join(", ", calledTools)}]。");
        }

        return new EvalResult(evalCase, failures.Count == 0, failures, answer, calledTools, error);
    }

    /// <summary>
    /// 比较期望与实际的工具调用序列。
    /// </summary>
    /// <param name="expected">期望序列。</param>
    /// <param name="actual">实际序列。</param>
    /// <returns>完全一致返回 <see langword="true"/>。</returns>
    private static bool ToolsMatch(IReadOnlyList<string> expected, IReadOnlyList<string> actual)
    {
        if (expected.Count != actual.Count)
        {
            return false;
        }

        for (var i = 0; i < expected.Count; i++)
        {
            if (!string.Equals(expected[i], actual[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
