using System.Text.Json.Serialization;

namespace ReActAgent.Eval;

/// <summary>
/// 表示一条评测用例。
/// </summary>
/// <remarks>
/// <para>用例以 JSONL 存储，每行一个 JSON 对象；字段名与本记录的属性名一致
/// （采用 camelCase 命名策略）。</para>
/// <para><b>期望的匹配方式：</b>三者同时生效，任一不满足即判定失败——
/// "包含"检查最终答案，"工具序列"检查执行过程，"精确"检查最终答案全文。</para>
/// </remarks>
public sealed record EvalCase
{
    /// <summary>
    /// 获取用例标识；同一份数据集中必须唯一。
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// 获取送入 Agent 的用户输入。
    /// </summary>
    public string Input { get; init; } = string.Empty;

    /// <summary>
    /// 获取期望最终答案包含的文本。
    /// </summary>
    public string? ExpectContains { get; init; }

    /// <summary>
    /// 获取期望最终答案的精确文本；为 <see langword="null"/> 时不检查。
    /// </summary>
    public string? ExpectExact { get; init; }

    /// <summary>
    /// 获取期望按顺序执行的工具名序列；为空表示不检查工具调用。
    /// </summary>
    public IReadOnlyList<string> ExpectTools { get; init; } = [];

    /// <summary>
    /// 获取用例备注，仅用于人工阅读。
    /// </summary>
    public string? Note { get; init; }

    /// <summary>
    /// 获取是否要求最终答案非空。
    /// </summary>
    /// <remarks>
    /// 默认要求非空：空答案几乎总是缺陷。
    /// </remarks>
    public bool RequireNonEmptyAnswer { get; init; } = true;
}
