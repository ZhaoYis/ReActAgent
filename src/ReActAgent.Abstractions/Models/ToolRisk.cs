namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 标识一次工具调用的风险等级。
/// </summary>
/// <remarks>
/// 风险等级只用于决定"是否需要人工确认"，不代表工具本身的安全性结论。
/// </remarks>
public enum ToolRisk
{
    /// <summary>
    /// 只读操作：不改变外部状态（例如读取文件、计算表达式）。
    /// </summary>
    ReadOnly = 0,

    /// <summary>
    /// 有副作用但可逆或影响有限的操作（例如写入沙箱内的文件）。
    /// </summary>
    Mutating = 1,

    /// <summary>
    /// 高风险操作：影响难以撤销或可逃出沙箱（例如执行进程、发起写请求）。
    /// </summary>
    Dangerous = 2,
}
