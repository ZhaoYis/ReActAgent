namespace ReActAgent.HttpApi.Contracts;

/// <summary>
/// 表示流式响应中的一条 SSE 事件。
/// </summary>
/// <param name="Type">事件类型：<c>delta</c>、<c>event</c> 或 <c>done</c>。</param>
/// <param name="Data">事件数据（JSON 文本）。</param>
public sealed record SseEvent(string Type, string Data);
