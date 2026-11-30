namespace ReActAgent.Tools.Skills;

/// <summary>
/// frontmatter 解析的结果。
/// </summary>
/// <remarks>
/// 解析失败不是异常：调用方据此跳过该技能并告警，保证单个坏文件不影响整批装载。
/// </remarks>
internal sealed record SkillParseResult
{
    private SkillParseResult(
        bool isValid,
        string name,
        string description,
        string body,
        string? error)
    {
        IsValid = isValid;
        Name = name;
        Description = description;
        Body = body;
        Error = error;
    }

    /// <summary>
    /// 获取解析是否成功。
    /// </summary>
    public bool IsValid { get; }

    /// <summary>
    /// 获取技能名称；解析失败时为空字符串。
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 获取技能用途说明；解析失败时为空字符串。
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// 获取技能正文；解析失败时为空字符串。
    /// </summary>
    public string Body { get; }

    /// <summary>
    /// 获取失败原因；解析成功时为 <see langword="null"/>。
    /// </summary>
    public string? Error { get; }

    /// <summary>
    /// 创建一条解析成功的结果。
    /// </summary>
    /// <param name="name">技能名称。</param>
    /// <param name="description">技能用途说明。</param>
    /// <param name="body">技能正文。</param>
    /// <returns>成功结果。</returns>
    public static SkillParseResult Valid(string name, string description, string body) =>
        new(true, name, description, body, null);

    /// <summary>
    /// 创建一条解析失败的结果。
    /// </summary>
    /// <param name="error">失败原因。</param>
    /// <returns>失败结果。</returns>
    public static SkillParseResult Invalid(string error) =>
        new(false, string.Empty, string.Empty, string.Empty, error);
}
