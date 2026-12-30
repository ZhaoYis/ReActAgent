using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.HttpApi.Contracts;
using ReActAgent.HttpApi.Sse;

namespace ReActAgent.HttpApi.Controllers;

/// <summary>
/// 提供对话相关的 HTTP 接口。
/// </summary>
[ApiController]
[Route("chat")]
public sealed class ChatController : ControllerBase
{
    private IAgent Agent { get; }

    private IRequestTraceSink? RequestTrace { get; }

    /// <summary>
    /// 使用 Agent 与请求级轨迹出口初始化控制器。
    /// </summary>
    /// <param name="agent">执行对话的智能体。</param>
    /// <param name="requestTrace">
    /// 请求级轨迹出口；为 <see langword="null"/> 时不推送增量与事件帧。
    /// </param>
    public ChatController(IAgent agent, IRequestTraceSink? requestTrace = null)
    {
        ArgumentNullException.ThrowIfNull(agent);

        Agent = agent;
        RequestTrace = requestTrace;
    }

    /// <summary>
    /// 处理一次同步对话。
    /// </summary>
    /// <param name="request">请求体。</param>
    /// <param name="ct">取消令牌，客户端断开时随之取消。</param>
    /// <returns>最终答案、迭代轮数、token 用量与估算费用。</returns>
    /// <remarks>
    /// 失败时以 ProblemDetails 描述原因：400 表示请求不可用，502 表示下游模型调用失败。
    /// </remarks>
    [HttpPost]
    [ProducesResponseType(typeof(ChatResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<ChatResponseDto>> ChatAsync(
        [FromBody] ChatRequestDto request,
        CancellationToken ct)
    {
        if (!IsValidRequest(request))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "请求需要输入文本，或提供完整的会话决策。");
        }

        try
        {
            var result = await RunAsync(Agent, request, ct).ConfigureAwait(false);

            return Ok(SseEventFormatter.ToResponse(result));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 客户端已断开：没有可送达的响应体，只标记状态码。
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (Exception ex)
        {
            return Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "模型调用失败。",
                detail: ex.Message);
        }
    }

    /// <summary>
    /// 处理一次流式对话。
    /// </summary>
    /// <param name="request">请求体。</param>
    /// <param name="ct">取消令牌，客户端断开时随之取消。</param>
    /// <returns>空结果：响应体已由本方法直接写出。</returns>
    /// <remarks>
    /// 响应头在写出首帧之前发出：SSE 一旦开始就不能再改状态码。
    /// </remarks>
    [HttpPost("stream")]
    [ProducesResponseType(typeof(SseEvent), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChatStreamAsync(
        [FromBody] ChatRequestDto request,
        CancellationToken ct)
    {
        if (!IsValidRequest(request))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "请求需要输入文本，或提供完整的会话决策。");
        }

        var response = Response;
        var channel = Channel.CreateUnbounded<string>();

        // 先把响应头发出：SSE 一旦开始就不能再改状态码。
        response.ContentType = "text/event-stream";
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
            // 挂载 SSE 出口：模型增量与轨迹事件在本轮执行期间实时推送。
            RequestTrace?.Attach(new SseTraceSink(channel));

            var result = await RunAsync(Agent, request, ct).ConfigureAwait(false);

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
            // 先摘除出口再关闭通道：避免执行结束后仍有帧写入已关闭的通道。
            RequestTrace?.Detach();
            channel.Writer.TryComplete();
            await drain.ConfigureAwait(false);
        }

        // 响应体已写出，返回空结果避免 MVC 再写一份响应体。
        return new EmptyResult();
    }

    /// <summary>
    /// 按请求选择执行入口。
    /// </summary>
    /// <param name="agent">被执行的 Agent。</param>
    /// <param name="request">请求体。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>执行结果。</returns>
    private static Task<AgentResult> RunAsync(
        IAgent agent,
        ChatRequestDto request,
        CancellationToken ct)
    {
        if (HasDecision(request))
        {
            return agent.ResumeWithDecisionAsync(
                request.SessionId!,
                new PendingInteractionDecision
                {
                    InteractionId = request.InteractionId!,
                    Value = request.Decision!
                },
                ct);
        }

        return string.IsNullOrWhiteSpace(request.SessionId)
            ? agent.RunAsync(request.Input!, ct)
            : agent.ResumeAsync(request.SessionId!, request.Input!, ct);
    }

    private static bool IsValidRequest(ChatRequestDto request)
    {
        return HasDecision(request)
            ? !string.IsNullOrWhiteSpace(request.SessionId)
              && !string.IsNullOrWhiteSpace(request.InteractionId)
              && !string.IsNullOrWhiteSpace(request.Decision)
            : !string.IsNullOrWhiteSpace(request.Input);
    }

    private static bool HasDecision(ChatRequestDto request)
    {
        return request.InteractionId is not null || request.Decision is not null;
    }
}
