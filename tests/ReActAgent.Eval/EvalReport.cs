namespace ReActAgent.Eval;

/// <summary>
/// 汇总一次评测的结果并渲染成可读报告。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只做汇总与渲染，不参与判定。</para>
/// <para><b>线程安全：</b>本类型不可变。</para>
/// </remarks>
public sealed record EvalReport(IReadOnlyList<EvalResult> Results)
{
    /// <summary>
    /// 获取用例总数。
    /// </summary>
    public int Total => Results.Count;

    /// <summary>
    /// 获取通过用例数。
    /// </summary>
    public int Passed => Results.Count(r => r.Passed);

    /// <summary>
    /// 获取失败用例数。
    /// </summary>
    public int Failed => Total - Passed;

    /// <summary>
    /// 获取通过率；没有用例时返回 0。
    /// </summary>
    public double PassRate => Total == 0 ? 0d : (double)Passed / Total;

    /// <summary>
    /// 渲染成文本报告。
    /// </summary>
    /// <param name="title">报告标题。</param>
    /// <returns>多行文本报告。</returns>
    public string Render(string title = "评测报告")
    {
        var lines = new List<string>
        {
            $"=== {title} ===",
            $"总计 {Total} 条，通过 {Passed} 条，失败 {Failed} 条，通过率 {PassRate:P1}",
        };

        foreach (var result in Results)
        {
            var mark = result.Passed ? "PASS" : "FAIL";
            lines.Add($"[{mark}] {result.Case.Id}：{result.FailureText}");

            if (!result.Passed && !string.IsNullOrEmpty(result.Answer))
            {
                lines.Add($"      实际答案：{Truncate(result.Answer)}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// 截断过长文本，便于在报告里展示。
    /// </summary>
    /// <param name="text">原始文本。</param>
    /// <param name="maxChars">最大字符数。</param>
    /// <returns>截断后的文本。</returns>
    private static string Truncate(string text, int maxChars = 200)
    {
        if (text.Length <= maxChars)
        {
            return text;
        }

        return string.Concat(text.AsSpan(0, maxChars), "…");
    }
}
