using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象对话补全能力，屏蔽具体模型厂商的协议差异。
/// </summary>
public interface IChatModel
{
    /// <summary>
    /// 发起一次非流式的对话补全调用。
    /// </summary>
    /// <param name="request">补全请求，包含消息历史与可选的工具定义。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的请求。</param>
    /// <returns>模型返回的完整响应，包含生成内容、工具调用与 token 用量。</returns>
    /// <exception cref="Exceptions.ModelInvocationException">网络异常或服务端返回错误状态码，且重试次数已耗尽时抛出。</exception>
    /// <exception cref="Exceptions.ProtocolException">响应体无法解析为约定的协议结构时抛出。</exception>
    Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default);

    /// <summary>
    /// 发起一次流式的对话补全调用，按增量片段产出结果。
    /// </summary>
    /// <param name="request">补全请求；<see cref="ChatRequest.Stream"/> 会被强制置为 <see langword="true"/>。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的请求。</param>
    /// <returns>增量片段的异步序列；流被中断时序列以异常结束，不会提交半截消息。</returns>
    /// <exception cref="NotSupportedException">实现不支持流式时抛出。</exception>
    /// <exception cref="Exceptions.ModelInvocationException">网络异常或服务端返回错误状态码，且重试次数已耗尽时抛出。</exception>
    /// <exception cref="Exceptions.ProtocolException">增量片段无法解析为约定的协议结构时抛出。</exception>
    IAsyncEnumerable<ChatResponseChunk> StreamAsync(ChatRequest request, CancellationToken ct = default);
}
