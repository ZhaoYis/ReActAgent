using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ReActAgent.Abstractions;

namespace ReActAgent.Hosting;

/// <summary>
/// 映射对话相关的 HTTP 端点。
/// </summary>
/// <remarks>
/// <para><b>端点：</b><c>POST /chat</c> 同步返回；<c>POST /chat/stream</c> 以 SSE 推送；
/// <c>GET /health</c> 返回存活状态。</para>
/// <para><b>失败语义：</b>输入为空返回 400；模型调用失败返回 502 并附上原因，
/// 不返回空 200——空成功会让调用方误以为任务已完成。</para>
/// </remarks>
public static class ChatEndpoints
{
    /// <summary>
    /// 把端点映射到应用上。
    /// </summary>
    /// <param name="app">应用实例。</param>
    /// <returns>同一应用实例，便于链式调用。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> 为 <see langword="null"/> 时抛出。</exception>
    public static WebApplication MapChatEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/chat", HandleChatAsync);
        app.MapPost("/chat/stream", HandleChatStreamAsync);
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

        return app;
    }

    /// <summary>
    /// 处理一次同步对话。
    /// </summary>
    /// <param name="request">请求体。</param>
    /// <param name="factory">Agent 工厂。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>执行结果。</returns>
    private static async Task<IResult> HandleChatAsync(
        [FromBody] ChatRequestDto request,
        HostingAgentFactory factory,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Input))
        {
            return Results.BadRequest(new { error = "输入不能为空。" });
        }

        try
        {
            var agent = factory.Create();
            var result = await RunAsync(agent, request, ct).ConfigureAwait(false);

            return Results.Ok(SseEventFormatter.ToResponse(result));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (Exception ex)
        {
            return Results.Json(
                new { error = ex.Message },
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    /// <summary>
    /// 处理一次流式对话。
    /// </summary>
    /// <param name="context">HTTP 上下文。</param>
    /// <param name="request">请求体。</param>
    /// <param name="factory">Agent 工厂。</param>
    /// <returns>SSE 响应。</returns>
    private static async Task HandleChatStreamAsync(
        HttpContext context,
        [FromBody] ChatRequestDto request,
        HostingAgentFactory factory)
    {
        var ct = context.RequestAborted;
        var response = context.Response;

        if (string.IsNullOrWhiteSpace(request.Input))
        {
            await WriteErrorAsync(response, "输入不能为空。", ct).ConfigureAwait(false);
            return;
        }

        var channel = Channel.CreateUnbounded<string>();
        var sink = new SseTraceSink(channel);

        // 先把响应头发出：SSE 一旦开始就不能再改状态码。
        response.Headers.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        response.Headers["X-Accel-Buffering"] = "no";

        var drain = Task.Run(async () =>
        {
            await foreach (var frame in channel.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                await response.WriteAsync(frame, ct).ConfigureAwait(false);
                await response.Body.FlushAsync(ct).ConfigureAwait(false);
            }
        }, ct);

        try
        {
            var agent = factory.Create(sink);
            var result = await RunAsync(agent, request, ct).ConfigureAwait(false);

            channel.Writer.TryWrite(SseEventFormatter.Format(
                SseEventFormatter.DoneEvent,
                SseEventFormatter.Done(result).Data));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 客户端断开：不再写事件。
        }
        catch (Exception ex)
        {
            channel.Writer.TryWrite(SseEventFormatter.Format(
                SseEventFormatter.EventEvent,
                JsonSerializer.Serialize(new { error = ex.Message })));
        }
        finally
        {
            channel.Writer.TryComplete();
            await drain.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 按请求选择执行入口。
    /// </summary>
    /// <param name="agent">被执行的 Agent。</param>
    /// <param name="request">请求体。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>执行结果。</returns>
    private static Task<Abstractions.Models.AgentResult> RunAsync(
        IAgent agent,
        ChatRequestDto request,
        CancellationToken ct) =>
        string.IsNullOrWhiteSpace(request.SessionId)
            ? agent.RunAsync(request.Input!, ct)
            : agent.ResumeAsync(request.SessionId!, request.Input!, ct);

    /// <summary>
    /// 写出错误信息。
    /// </summary>
    /// <param name="response">HTTP 响应。</param>
    /// <param name="message">错误说明。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步操作的任务。</returns>
    private static async Task WriteErrorAsync(HttpResponse response, string message, CancellationToken ct)
    {
        response.StatusCode = StatusCodes.Status400BadRequest;
        await response.WriteAsync(JsonSerializer.Serialize(new { error = message }), ct).ConfigureAwait(false);
    }
}
