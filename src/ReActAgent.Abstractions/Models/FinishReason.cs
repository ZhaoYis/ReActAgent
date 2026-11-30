namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 标识模型停止生成的原因。
/// </summary>
public enum FinishReason
{
    /// <summary>
    /// 未识别或服务端未返回停止原因时的占位值，不代表任何具体语义。
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 模型正常生成了完整回复并主动停止。
    /// </summary>
    Stop = 1,

    /// <summary>
    /// 因达到最大生成长度上限而截断。
    /// </summary>
    Length = 2,

    /// <summary>
    /// 因模型请求调用工具而暂停生成。
    /// </summary>
    ToolCalls = 3,

    /// <summary>
    /// 因内容安全策略触发而被中断。
    /// </summary>
    ContentFilter = 4,
}
