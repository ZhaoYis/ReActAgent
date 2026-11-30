using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象模型服务的提供方，负责按调用画像创建模型客户端。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现必须如实声明能力位（是否支持流式、是否支持原生工具调用），
/// 上层据此选择推理策略，避免把不支持的能力发给模型。</para>
/// <para><b>线程安全：</b><see cref="CreateChatModel"/> 应允许并发调用。</para>
/// </remarks>
public interface IModelProvider
{
    /// <summary>
    /// 获取提供方名称，用于配置选择与日志标识。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 获取该提供方产出的模型是否支持流式输出。
    /// </summary>
    bool SupportsStreaming { get; }

    /// <summary>
    /// 获取该提供方产出的模型是否支持原生工具调用（function calling）。
    /// </summary>
    bool SupportsNativeToolCalls { get; }

    /// <summary>
    /// 按调用画像创建一个模型客户端实例。
    /// </summary>
    /// <param name="profile">调用画像，包含模型名、地址与凭据等。</param>
    /// <returns>可用于发起补全调用的模型客户端。</returns>
    IChatModel CreateChatModel(ModelProfile profile);
}
