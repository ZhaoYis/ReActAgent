namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象把文本转换为向量的能力。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>本端口只负责\"文本 → 向量\"，
/// 不包含文档切分、向量存储与相似度检索——那三件事各有独立的抽象，
/// 混在一起会让端口无法被单独替换与测试。</para>
/// <para><b>契约：</b>实现必须保证同一模型下的向量维度一致；
/// 调用方需要自行保证同一个存储里不混用不同模型的向量。</para>
/// <para><b>幂等性：</b>同一段文本重复调用应得到相同向量。</para>
/// <para><b>线程安全：</b>实现必须允许并发调用。</para>
/// <para><b>失败语义：</b>网络或协议异常应抛出
/// <see cref="Exceptions.ModelInvocationException"/> 或 <see cref="Exceptions.ProtocolException"/>。</para>
/// </remarks>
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
