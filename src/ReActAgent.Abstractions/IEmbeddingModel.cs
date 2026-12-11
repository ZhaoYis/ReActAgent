namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象把文本转换为向量的能力。
/// </summary>
public interface IEmbeddingModel
{
    /// <summary>
    /// 把若干段文本转换为向量。
    /// </summary>
    /// <param name="texts">待转换的文本；为空时返回空集合。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的请求。</param>
    /// <returns>与输入一一对应的向量集合，顺序与输入一致。</returns>
    /// <exception cref="Exceptions.ModelInvocationException">网络异常或服务端返回错误状态码时抛出。</exception>
    /// <exception cref="Exceptions.ProtocolException">响应体无法解析为约定的协议结构时抛出。</exception>
    Task<IReadOnlyList<float[]>> EmbedAsync(
        IReadOnlyList<string> texts,
        CancellationToken ct = default);
}
