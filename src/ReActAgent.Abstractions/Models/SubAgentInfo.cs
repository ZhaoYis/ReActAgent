namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 描述一个可被委派的子代理。
/// </summary>
/// <param name="Name">子代理名称，全局唯一，建议使用 <c>snake_case</c>。</param>
/// <param name="Description">子代理的职责说明；会拼进委派工具的描述，供模型选择。</param>
public sealed record SubAgentInfo(string Name, string Description);
