using System.Net;
using System.Text;

namespace ReActAgent.Tests.Fakes;

/// <summary>
/// 拦截 HTTP 请求的测试替身。
/// </summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();

    /// <summary>
    /// 获取已收到的请求对象。
    /// </summary>
    public List<HttpRequestMessage> Requests { get; } = [];

    /// <summary>
    /// 获取已收到的请求体文本。
    /// </summary>
    public List<string> RequestBodies { get; } = [];

    /// <summary>
    /// 排入一个 JSON 响应。
    /// </summary>
    public StubHttpMessageHandler EnqueueJson(string json, HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return Enqueue(_ => new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
    }

    /// <summary>
    /// 排入一个纯文本响应。
    /// </summary>
    public StubHttpMessageHandler EnqueueText(string text, HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return Enqueue(_ => new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(text, Encoding.UTF8, "text/plain")
        });
    }

    /// <summary>
    /// 排入一个 SSE 流式响应。
    /// </summary>
    /// <param name="chunks">逐个下发的数据片段；每片以 <c>data: </c> 开头并以空行结束。</param>
    public StubHttpMessageHandler EnqueueSse(params string[] chunks)
    {
        return Enqueue(_ =>
        {
            var builder = new StringBuilder();
            foreach (var chunk in chunks)
            {
                builder.Append("data: ").Append(chunk).Append("\n\n");
            }

            builder.Append("data: [DONE]\n\n");

            var content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(builder.ToString())));
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });
    }

    /// <summary>
    /// 排入一个自定义响应。
    /// </summary>
    public StubHttpMessageHandler Enqueue(Func<HttpRequestMessage, HttpResponseMessage> factory)
    {
        _responses.Enqueue(factory);
        return this;
    }

    /// <summary>
    /// 处理请求。
    /// </summary>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Requests.Add(request);
        RequestBodies.Add(request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken));

        if (_responses.Count == 0)
        {
            throw new InvalidOperationException("测试替身没有可用的响应：测试用例的响应数量少于实际请求次数。");
        }

        return _responses.Dequeue()(request);
    }
}
