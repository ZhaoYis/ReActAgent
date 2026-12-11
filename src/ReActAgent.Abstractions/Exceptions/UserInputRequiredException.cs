using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示工具需要人工输入才能继续。
/// </summary>
public sealed class UserInputRequiredException : ReActException
{
    /// <summary>
    /// 使用给定的问题初始化异常。
    /// </summary>
    /// <param name="question">需要用户回答的问题。</param>
    /// <param name="innerException">导致本次失败的内部异常；通常为 <see langword="null"/>。</param>
    /// <param name="options">用户可选择的选项；为空时表示自由文本回答。</param>
    /// <exception cref="ArgumentException"><paramref name="question"/> 为空时抛出。</exception>
    public UserInputRequiredException(
        string question,
        Exception? innerException = null,
        IReadOnlyList<PendingInteractionOption>? options = null)
        : base(BuildMessage(question), innerException)
    {
        Question = question;
        Options = options ?? [];
    }

    /// <summary>
    /// 获取需要用户回答的问题。
    /// </summary>
    public string Question { get; }

    /// <summary>
    /// 获取供用户选择的选项；自由文本问题没有选项。
    /// </summary>
    public IReadOnlyList<PendingInteractionOption> Options { get; }

    /// <summary>
    /// 构造异常说明，并在构造阶段完成参数校验。
    /// </summary>
    /// <param name="question">需要用户回答的问题。</param>
    /// <returns>异常说明文本。</returns>
    private static string BuildMessage(string question)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);

        return $"需要人工输入：{question}";
    }
}
