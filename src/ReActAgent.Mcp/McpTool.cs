using System.Text.Json;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Mcp;

/// <summary>
/// 把 MCP 服务器提供的工具适配为本地 <see cref="ITool"/>。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>取决于远端工具的实现，本地无法判定，
/// 因此在工具说明中不做额外承诺，使用者需自行评估服务器的可信度。</para>
/// <para><b>失败条件：</b>调用失败时抛出 <see cref="ToolExecutionException"/>，
/// 由执行器转换为错误观测回喂模型。</para>
/// </remarks>
public sealed class McpTool : ITool
{
    private readonly McpClient _client;
    private readonly McpToolDescriptor _descriptor;

    /// <summary>
    /// 使用给定的客户端与工具描述初始化适配器。
    /// </summary>
    /// <param name="client">MCP 客户端。</param>
    /// <param name="descriptor">工具描述符。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public McpTool(McpClient client, McpToolDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(descriptor);

        _client = client;
        _descriptor = descriptor;
    }

    /// <summary>
    /// 获取工具名称，全局唯一，带服务器前缀以避免与其它来源冲突。
    /// </summary>
    public string Name => $"mcp__{_client.ServerName}__{_descriptor.Name}";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public string Description => _descriptor.Description;

    /// <summary>
    /// 获取描述工具参数结构的 JSON Schema。
    /// </summary>
    public JsonElement ParametersSchema => _descriptor.InputSchema.Clone();

    /// <summary>
    /// 调用远端工具。
    /// </summary>
    /// <param name="call">待执行的调用请求。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的调用。</param>
    /// <returns>执行结果。</returns>
    /// <exception cref="ToolExecutionException">远端调用失败时抛出。</exception>
    public async Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(call);

        try
        {
            var content = await _client
                .CallToolAsync(_descriptor.Name, call.ArgumentsJson, ct)
                .ConfigureAwait(false);

            return ToolResult.Success(call.Id, content);
        }
        catch (McpException ex)
        {
            throw new ToolExecutionException($"调用 MCP 工具 {_descriptor.Name} 失败：{ex.Message}", ex)
            {
                ToolName = Name,
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ToolExecutionException($"调用 MCP 工具 {_descriptor.Name} 失败：{ex.Message}", ex)
            {
                ToolName = Name,
            };
        }
    }
}
