using ReActAgent.Abstractions.Models;

namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象对话补全能力，屏蔽具体模型厂商的协议差异。
/// </summary>
/// <remarks>
/// <para><b>契约：</b>实现类必须声明自身是否支持流式；不支持流式时
/// <see cref="StreamAsync"/> 应抛出 <see cref="NotSupportedException"/>，
/// 调用方据此降级到 <see cref="CompleteAsync"/>。</para>
/// <para><b>线程安全：</b>实现必须允许多线程并发调用；同一实例的多次调用之间不得共享可变状态。</para>
/// <para><b>生命周期：</b>实现持有 <c>HttpClient</c> 时不得自行释放，应交由
/// <c>IHttpClientFactory</c> 管理，避免释放后被复用。</para>
/// <para><b>可重试性：</b>实现应将可重试故障（限流、服务端错误）转换为
/// <see cref="Exceptions.ModelInvocationException"/> 并附带状态码，
/// 由上层重试策略决定是否重试。</para>
/// </remarks>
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
