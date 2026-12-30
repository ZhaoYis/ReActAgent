using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Sessions;

/// <summary>
/// 负责会话快照与磁盘 JSON 之间的转换。
/// </summary>
internal sealed class SessionFileCodec
{
    /// <summary>
    /// 当前写入的文档版本号。
    /// </summary>
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// 把会话快照编码为 JSON 文本。
    /// </summary>
    /// <param name="session">待编码的会话快照。</param>
    /// <returns>JSON 文本。</returns>
    public string Serialize(AgentSession session)
    {
        var document = new SessionDocument
        {
            Version = CurrentVersion,
            SessionId = session.SessionId,
            CreatedAt = session.CreatedAt,
            UpdatedAt = session.UpdatedAt,
            Metadata = session.Metadata.Count == 0
                ? null
                : new Dictionary<string, string>(session.Metadata, StringComparer.Ordinal),
            Messages = session.Messages.Select(MessageDocument.From).ToList(),
            State = session.State,
            PendingToolCall = session.PendingToolCall is null ? null : ToolCallDocument.From(session.PendingToolCall),
            PendingInteraction = session.PendingInteraction
        };

        return JsonSerializer.Serialize(document, SerializerOptions);
    }

    /// <summary>
    /// 把 JSON 文本解码为会话快照。
    /// </summary>
    /// <param name="json">JSON 文本。</param>
    /// <returns>解码得到的会话快照。</returns>
    /// <exception cref="Abstractions.Exceptions.SessionStorageException">文本不是合法 JSON、结构不完整或版本过新时抛出。</exception>
    public AgentSession Deserialize(string json)
    {
        SessionDocument? document;

        try
        {
            document = JsonSerializer.Deserialize<SessionDocument>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new Abstractions.Exceptions.SessionStorageException(
                $"会话文件不是合法的 JSON：{ex.Message}", ex);
        }

        if (document is null)
        {
            throw new Abstractions.Exceptions.SessionStorageException("会话文件内容为空。");
        }

        if (document.Version > CurrentVersion)
        {
            throw new Abstractions.Exceptions.SessionStorageException(
                $"会话文件版本 {document.Version} 高于当前实现支持的版本 {CurrentVersion}。");
        }

        if (string.IsNullOrWhiteSpace(document.SessionId))
        {
            throw new Abstractions.Exceptions.SessionStorageException("会话文件缺少会话标识。");
        }

        var messages = new List<ChatMessage>();

        foreach (var message in document.Messages ?? [])
        {
            messages.Add(message.ToChatMessage());
        }

        return new AgentSession
        {
            SessionId = document.SessionId,
            CreatedAt = document.CreatedAt,
            UpdatedAt = document.UpdatedAt,
            Metadata = document.Metadata is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(document.Metadata, StringComparer.Ordinal),
            Messages = messages,
            State = document.State,
            PendingToolCall = document.PendingToolCall?.ToToolCall(),
            PendingInteraction = document.PendingInteraction
        };
    }

    /// <summary>
    /// 从完整的会话文件文本中读取会话标识。
    /// </summary>
    /// <param name="json">会话文件全文。</param>
    /// <returns>会话标识；文件不可解析时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 这是 <see cref="TryReadSessionId(Stream, int)"/> 的回落路径：
    /// 头部读不到标识时用它保证列举结果与全量读取一致。
    /// </remarks>
    public static string? TryReadSessionId(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("sessionId", out var id)
                ? id.GetString()
                : null;
        }
        catch (JsonException)
        {
            // 列举场景下遇到损坏文件不应中断整体流程：跳过即可。
            return null;
        }
    }

    /// <summary>
    /// 从会话文件流中读取会话标识，只解析文件头部。
    /// </summary>
    /// <param name="stream">会话文件流。</param>
    /// <param name="bufferSize">读取缓冲区大小（字节）。</param>
    /// <returns>会话标识；前缀内没有该字段时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// <para>会话标识是文档的第二个字段，总在文件头部。
    /// 这里用增量解析器读到它就停：列举会话时不需要把每个会话文件
    /// （上限可到几 MB）整个读进内存。</para>
    /// <para>返回 <see langword="null"/> 表示"头部没找到"，
    /// 调用方应回落到整文件读取，保证列举结果与全量读取完全一致。</para>
    /// </remarks>
    public static string? TryReadSessionId(Stream stream, int bufferSize = 4096)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrWhiteSpace(nameof(bufferSize));

        var buffer = new byte[bufferSize];
        var bytesInBuffer = 0;
        var state = new JsonReaderState();
        var readMore = true;

        while (readMore)
        {
            if (bytesInBuffer == buffer.Length)
            {
                // 缓冲区已满仍未读到标识：交回调用方回落处理。
                return null;
            }

            var read = stream.Read(buffer, bytesInBuffer, buffer.Length - bytesInBuffer);

            if (read == 0)
            {
                readMore = false;
            }

            bytesInBuffer += read;

            var consumed = 0;

            try
            {
                var reader = new Utf8JsonReader(buffer.AsSpan(0, bytesInBuffer), !readMore, state);

                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.PropertyName
                        && reader.ValueTextEquals("sessionId")
                        && reader.Read()
                        && reader.TokenType == JsonTokenType.String)
                    {
                        return reader.GetString();
                    }
                }

                state = reader.CurrentState;
                consumed = (int)reader.BytesConsumed;
            }
            catch (JsonException)
            {
                // 损坏或截断的文件：列举场景下跳过即可。
                return null;
            }

            // 把尚未消费的部分挪到缓冲区头部，为下一轮读取腾出空间。
            if (consumed > 0)
            {
                Buffer.BlockCopy(buffer, consumed, buffer, 0, bytesInBuffer - consumed);
                bytesInBuffer -= consumed;
            }
        }

        return null;
    }

    /// <summary>
    /// 会话文件的文档结构。
    /// </summary>
    private sealed class SessionDocument
    {
        public int Version { get; init; } = CurrentVersion;

        public string SessionId { get; init; } = string.Empty;

        public DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset UpdatedAt { get; init; }

        public Dictionary<string, string>? Metadata { get; init; }

        public List<MessageDocument>? Messages { get; init; }

        public AgentSessionState State { get; init; } = AgentSessionState.Active;

        public ToolCallDocument? PendingToolCall { get; init; }

        public PendingInteraction? PendingInteraction { get; init; }
    }

    /// <summary>
    /// 单条消息的文档结构。
    /// </summary>
    private sealed class MessageDocument
    {
        public string Role { get; init; } = nameof(ChatRole.User);

        public string Content { get; init; } = string.Empty;

        public List<ToolCallDocument>? ToolCalls { get; init; }

        public string? ToolCallId { get; init; }

        public static MessageDocument From(ChatMessage message)
        {
            return new MessageDocument
            {
                Role = message.Role.ToString(),
                Content = message.Content,
                ToolCalls = message.ToolCalls.Count == 0
                    ? null
                    : message.ToolCalls.Select(ToolCallDocument.From).ToList(),
                ToolCallId = message.ToolCallId
            };
        }

        public ChatMessage ToChatMessage()
        {
            var role = Enum.TryParse<ChatRole>(Role, true, out var parsed)
                ? parsed
                : throw new Abstractions.Exceptions.SessionStorageException(
                    $"会话文件中的消息角色 '{Role}' 无法识别。");

            var toolCalls = (ToolCalls ?? [])
                .Select(call => new ToolCall
                {
                    Id = call.Id,
                    FunctionName = call.FunctionName,
                    ArgumentsJson = call.ArgumentsJson
                })
                .ToList();

            return new ChatMessage
            {
                Role = role,
                Content = Content,
                ToolCalls = toolCalls,
                ToolCallId = ToolCallId
            };
        }
    }

    /// <summary>
    /// 工具调用的文档结构。
    /// </summary>
    private sealed class ToolCallDocument
    {
        public string Id { get; init; } = string.Empty;

        public string FunctionName { get; init; } = string.Empty;

        public string ArgumentsJson { get; init; } = "{}";

        public static ToolCallDocument From(ToolCall call)
        {
            return new ToolCallDocument
            {
                Id = call.Id,
                FunctionName = call.FunctionName,
                ArgumentsJson = call.ArgumentsJson
            };
        }

        /// <summary>
        /// 还原成领域模型。
        /// </summary>
        /// <returns>还原后的工具调用。</returns>
        public ToolCall ToToolCall()
        {
            return new ToolCall
            {
                Id = Id,
                FunctionName = FunctionName,
                ArgumentsJson = ArgumentsJson
            };
        }
    }
}
