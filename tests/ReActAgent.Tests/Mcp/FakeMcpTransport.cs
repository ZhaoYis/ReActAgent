using System.Text.Json.Nodes;
using System.Threading.Channels;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 可编程的 MCP 传输替身，直接工作在官方 SDK 的协议消息层。
/// </summary>
/// <remarks>
/// <para>替身实现 SDK 的 <see cref="IClientTransport"/> 与 <see cref="ITransport"/>：
/// 握手、分页与错误处理仍由 SDK 完成，替身只负责按方法名应答，
/// 因此测试覆盖的是真实协议流程，而不是被测代码自造的流程。</para>
/// </remarks>
public sealed class FakeMcpTransport : IClientTransport
{
    private readonly Channel<JsonRpcMessage> _inbound = Channel.CreateUnbounded<JsonRpcMessage>();

    /// <summary>
    /// 获取已发送消息对应的 JSON-RPC 方法名序列。
    /// </summary>
    public List<string> SentMethods { get; } = [];

    /// <summary>
    /// 获取已发送请求的参数，便于断言参数保真。
    /// </summary>
    public List<JsonNode?> SentParameters { get; } = [];

    /// <summary>
    /// 获取或设置应答逻辑；入参是方法名与请求参数，返回结果节点。
    /// </summary>
    /// <remarks>
    /// 返回 <see langword="null"/> 表示该方法不被支持，替身会回一个 JSON-RPC 错误。
    /// </remarks>
    public Func<string, JsonNode?, JsonNode?>? Responder { get; set; }

    /// <summary>
    /// 获取传输标识。
    /// </summary>
    public string Name => "fake-mcp";

    /// <summary>
    /// 获取会话是否已被释放。
    /// </summary>
    public bool Disposed { get; private set; }

    /// <summary>
    /// 建立连接。
    /// </summary>
    /// <param name="ct">取消令牌。</param>
    /// <returns>表示异步连接操作的任务。</returns>
    public Task<ITransport> ConnectAsync(CancellationToken ct = default)
    {
        return Task.FromResult<ITransport>(new FakeSession(this));
    }

    /// <summary>
    /// 关闭入站通道，模拟服务端断开连接。
    /// </summary>
    public void Close()
    {
        _inbound.Writer.TryComplete();
    }

    private sealed class FakeSession : ITransport
    {
        private readonly FakeMcpTransport _owner;

        public FakeSession(FakeMcpTransport owner)
        {
            _owner = owner;
        }

        public string? SessionId => null;

        public ChannelReader<JsonRpcMessage> MessageReader => _owner._inbound.Reader;

        public async Task SendMessageAsync(JsonRpcMessage message, CancellationToken cancellationToken = default)
        {
            if (message is not JsonRpcRequest request)
            {
                // 通知没有 id，不需要应答。
                return;
            }

            _owner.SentMethods.Add(request.Method);
            _owner.SentParameters.Add(request.Params?.DeepClone());

            var result = _owner.Responder?.Invoke(request.Method, request.Params);

            JsonRpcMessage response = result is null
                ? new JsonRpcError
                {
                    Id = request.Id,
                    Error = new JsonRpcErrorDetail { Code = -32601, Message = $"方法 {request.Method} 不被支持。" }
                }
                : new JsonRpcResponse { Id = request.Id, Result = result };

            await _owner._inbound.Writer.WriteAsync(response, cancellationToken).ConfigureAwait(false);
        }

        public ValueTask DisposeAsync()
        {
            _owner.Disposed = true;
            _owner._inbound.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// 构造一个标准的初始化结果。
    /// </summary>
    /// <param name="protocolVersion">服务端协商出的协议版本。</param>
    /// <returns>初始化结果节点。</returns>
    public static JsonNode InitializeResult(string protocolVersion = "2025-11-25")
    {
        return new JsonObject
        {
            ["protocolVersion"] = protocolVersion,
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject { ["listChanged"] = false }
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = "fake-server",
                ["version"] = "1.0.0"
            }
        };
    }

    /// <summary>
    /// 构造一个工具清单结果。
    /// </summary>
    /// <param name="tools">工具定义节点数组。</param>
    /// <returns>工具清单结果节点。</returns>
    public static JsonNode ToolsResult(params JsonObject[] tools)
    {
        return new JsonObject
        {
            ["tools"] = new JsonArray(tools.Select(tool => (JsonNode)tool).ToArray())
        };
    }

    /// <summary>
    /// 构造一个工具定义。
    /// </summary>
    /// <param name="name">工具名。</param>
    /// <param name="description">工具说明。</param>
    /// <returns>工具定义节点。</returns>
    public static JsonObject Tool(string name, string description = "说明")
    {
        return new JsonObject
        {
            ["name"] = name,
            ["description"] = description,
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["text"] = new JsonObject { ["type"] = "string" }
                }
            }
        };
    }

    /// <summary>
    /// 构造一个文本工具结果。
    /// </summary>
    /// <param name="text">文本内容。</param>
    /// <param name="isError">是否标记为失败。</param>
    /// <returns>工具结果节点。</returns>
    public static JsonNode TextResult(string text, bool isError = false)
    {
        return new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = text
                }
            },
            ["isError"] = isError
        };
    }
}
