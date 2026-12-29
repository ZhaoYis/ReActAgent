namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Resilience;
using ReActAgent.Tests.Fakes;

/// <summary>
/// 验证跨模型故障转移：什么时候切换、什么时候不切换。
/// </summary>
public sealed class FallbackChatModelTests
{
    [Fact]
    public async Task 主模型限流_自动切换到备用模型()
    {
        var primary = new FailingModel(new ModelInvocationException("限流") { StatusCode = 429 });
        var backup = new ScriptedChatModel();
        backup.EnqueueText("备用模型的答案");

        var model = new FallbackChatModel([primary, backup]);

        var response = await model.CompleteAsync(new ChatRequest { Messages = [ChatMessage.User("问题")] });

        response.Content.Should().Be("备用模型的答案");
        primary.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task 主模型鉴权失败_不切换_直接抛出()
    {
        var primary = new FailingModel(new ModelInvocationException("鉴权失败") { StatusCode = 401 });
        var backup = new ScriptedChatModel();
        backup.EnqueueText("不应被使用");

        var model = new FallbackChatModel([primary, backup]);

        var act = () => model.CompleteAsync(new ChatRequest { Messages = [ChatMessage.User("问题")] });

        await act.Should().ThrowAsync<ModelInvocationException>().WithMessage("*鉴权失败*");
        backup.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task 全部模型失败_抛出异常并说明全部失败()
    {
        var model = new FallbackChatModel(
        [
            new FailingModel(new ModelInvocationException("限流") { StatusCode = 429 }),
            new FailingModel(new ModelInvocationException("限流") { StatusCode = 429 }),
        ]);

        var act = () => model.CompleteAsync(new ChatRequest { Messages = [ChatMessage.User("问题")] });

        await act.Should().ThrowAsync<ModelInvocationException>().WithMessage("*全部 2 个模型*");
    }

    [Fact]
    public async Task 流式调用在产出分片前失败_切换到备用模型()
    {
        var primary = new FailingModel(new ModelInvocationException("服务端错误") { StatusCode = 503 });
        var backup = new ScriptedChatModel();
        backup.EnqueueText("备用模型的答案");

        var model = new FallbackChatModel([primary, backup]);

        var chunks = new List<ChatResponseChunk>();

        await foreach (var chunk in model.StreamAsync(new ChatRequest { Messages = [ChatMessage.User("问题")] }))
        {
            chunks.Add(chunk);
        }

        chunks.Should().ContainSingle();
        chunks[0].ContentDelta.Should().Be("备用模型的答案");
    }

    [Fact]
    public async Task 流式调用已产出分片后失败_不切换_异常原样抛出()
    {
        var primary = new FailingAfterChunkModel(new ModelInvocationException("服务端错误") { StatusCode = 503 });
        var backup = new ScriptedChatModel();
        backup.EnqueueText("不应被使用");

        var model = new FallbackChatModel([primary, backup]);

        var act = async () =>
        {
            await foreach (var _ in model.StreamAsync(new ChatRequest { Messages = [ChatMessage.User("问题")] }))
            {
                // 只需要触发异常。
            }
        };

        await act.Should().ThrowAsync<ModelInvocationException>().WithMessage("*服务端错误*");
        backup.Requests.Should().BeEmpty();
    }

    [Fact]
    public void 模型序列为空_抛出参数异常()
    {
        var act = () => new FallbackChatModel([]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void 模型序列含空元素_抛出参数异常()
    {
        var act = () => new FallbackChatModel([null!]);

        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// 总是以指定异常失败的模型客户端。
    /// </summary>
    private sealed class FailingModel : IChatModel
    {
        private readonly Exception _error;

        public FailingModel(Exception error)
        {
            _error = error;
        }

        public int CallCount { get; private set; }

        public Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default)
        {
            CallCount++;
            throw _error;
        }

        public async IAsyncEnumerable<ChatResponseChunk> StreamAsync(
            ChatRequest request,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            CallCount++;
            await Task.Yield();

            if (_error is not null)
            {
                throw _error;
            }

            // 永远不会走到这里：_error 总是非空。
            // 但迭代器方法必须含 yield 语句，编译器才会把它识别成异步流。
            yield return new ChatResponseChunk();
        }
    }

    /// <summary>
    /// 先产出一个分片再失败的模型客户端。
    /// </summary>
    private sealed class FailingAfterChunkModel : IChatModel
    {
        private readonly Exception _error;

        public FailingAfterChunkModel(Exception error)
        {
            _error = error;
        }

        public Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default) =>
            throw _error;

        public async IAsyncEnumerable<ChatResponseChunk> StreamAsync(
            ChatRequest request,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            yield return new ChatResponseChunk { ContentDelta = "片段" };
            await Task.Yield();
            throw _error;
        }
    }
}
