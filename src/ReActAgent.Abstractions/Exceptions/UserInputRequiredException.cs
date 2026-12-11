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
    /// <exception cref="ArgumentException"><paramref name="question"/> 为空时抛出。</exception>
    public UserInputRequiredException(string question, Exception? innerException = null)
        : base(BuildMessage(question), innerException)
    {
        Question = question;
    }

    /// <summary>
    /// 获取需要用户回答的问题。
    /// </summary>
    public string Question { get; }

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
