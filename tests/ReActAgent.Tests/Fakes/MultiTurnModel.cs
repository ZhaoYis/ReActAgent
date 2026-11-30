using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tests.Fakes;

/// <summary>
/// 把多个脚本化模型按顺序串起来，模拟多轮调用。
/// </summary>
public sealed class MultiTurnModel : IChatModel
{
    private readonly Queue<IChatModel> _models;

    /// <summary>
    /// 使用给定的模型序列初始化串联模型。
    /// </summary>
    /// <param name="models">按顺序使用的模型。</param>
    public MultiTurnModel(params IChatModel[] models)
    {
        _models = new Queue<IChatModel>(models);
    }

    /// <summary>
    /// 获取已发出的请求。
    /// </summary>
    public List<ChatRequest> Requests { get; } = [];

    /// <inheritdoc />
    public Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default)
    {
        Requests.Add(request);
        return Next().CompleteAsync(request, ct);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<ChatResponseChunk> StreamAsync(ChatRequest request, CancellationToken ct = default)
    {
        Requests.Add(request);
        return Next().StreamAsync(request, ct);
    }

    private IChatModel Next()
    {
        if (_models.Count == 0)
        {
            throw new InvalidOperationException("串联模型没有可用的后续模型。");
        }

        return _models.Dequeue();
    }
}
