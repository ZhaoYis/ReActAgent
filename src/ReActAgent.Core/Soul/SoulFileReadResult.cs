using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Soul;

/// <summary>
/// 人设文件的读取结果。
/// </summary>
/// <remarks>
/// <para><b>为什么用结果对象而不是多个 out 参数：</b>读取要同时返回内容、路径与失败原因，
/// 三个 out 参数会让调用点的可读性与可扩展性都变差。</para>
/// <para><b>失败语义：</b>读取失败不抛异常，由调用方决定回落到哪一份人设。</para>
/// </remarks>
internal sealed record SoulFileReadResult
{
    /// <summary>
    /// 获取读取是否成功。
    /// </summary>
    public bool IsSuccess { get; init; }

    /// <summary>
    /// 取读取到的人设正文；失败时为空字符串。
    /// </summary>
    /// <remarks>
    /// 字段名与 <see cref="AgentSoul.Description"/> 一致：
    /// 文件内容就是人设正文，叫"内容"会在调用点与"人设"混成两个概念。
    /// </remarks>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// 获取解析后的绝对路径；失败时为空字符串。
    /// </summary>
    public string ResolvedPath { get; init; } = string.Empty;

    /// <summary>
    /// 获取失败原因；成功时为空字符串。
    /// </summary>
    public string Error { get; init; } = string.Empty;

    /// <summary>
    /// 构造成功结果。
    /// </summary>
    /// <param name="description">人设正文。</param>
    /// <param name="resolvedPath">文件的绝对路径。</param>
    /// <returns>成功结果。</returns>
    public static SoulFileReadResult Success(string description, string resolvedPath) => new()
    {
        IsSuccess = true,
        Description = description,
        ResolvedPath = resolvedPath,
    };

    /// <summary>
    /// 构造失败结果。
    /// </summary>
    /// <param name="error">失败原因。</param>
    /// <returns>失败结果。</returns>
    public static SoulFileReadResult Failure(string error) => new()
    {
        IsSuccess = false,
        Error = error,
    };
}
