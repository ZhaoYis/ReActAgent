namespace ReActAgent.Abstractions.Exceptions;

/// <summary>
/// 表示请求调用的工具在注册表中不存在。
/// </summary>
public sealed class ToolNotFoundException : ReActException
{
    /// <summary>
    /// 使用给定的工具名初始化异常。
    /// </summary>
    /// <param name="toolName">未能在注册表中找到的工具名。</param>
    public ToolNotFoundException(string toolName)
        : base($"未找到名为 '{toolName}' 的工具。请确认工具已注册且名称拼写一致。")
    {
        ToolName = toolName;
    }

    /// <summary>
    /// 获取未能解析的工具名。
    /// </summary>
    public string ToolName { get; }
}
