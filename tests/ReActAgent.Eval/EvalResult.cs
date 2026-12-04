namespace ReActAgent.Eval;

/// <summary>
/// 表示一次评测的结果。
/// </summary>
/// <param name="Case">被评测的用例。</param>
/// <param name="Passed">是否通过全部检查。</param>
/// <param name="Failures">失败原因列表；通过时为空。</param>
/// <param name="Answer">模型给出的最终答案。</param>
/// <param name="CalledTools">实际执行的工具名序列。</param>
/// <param name="Error">执行过程中的异常说明；正常完成时为 <see langword="null"/>。</param>
public sealed record EvalResult(
    EvalCase Case,
    bool Passed,
    IReadOnlyList<string> Failures,
    string Answer,
    IReadOnlyList<string> CalledTools,
    string? Error)
{
    /// <summary>
    /// 获取失败原因的可读文本。
    /// </summary>
    /// <returns>以分号分隔的失败原因；通过时返回"通过"。</returns>
    public string FailureText => Failures.Count == 0 ? "通过" : string.Join("；", Failures);
}
