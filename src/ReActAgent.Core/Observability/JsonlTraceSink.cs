using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把轨迹以 JSON Lines 格式追加写入文件的实现。
/// </summary>
/// <remarks>
/// <para><b>行格式：</b>每行一个 JSON 对象，包含 <c>schemaVersion</c>、<c>seq</c>、
/// <c>timestamp</c>、<c>type</c> 四个公共字段，其余字段随事件类型变化。
/// <c>seq</c> 由本写入器分配，保证同一文件内连续递增。</para>
/// <para><b>写入策略：</b>内容增量频率很高（每个分片一行），若逐行落盘会产生大量写系统调用。
/// 因此内容增量默认不落盘，步骤与事件记录在写入后立即刷新。</para>
/// <para><b>安全：</b>写入前按 <see cref="TracingOptions.MaxEventChars"/> 截断文本，
/// 并按 <see cref="TracingOptions.RedactSecrets"/> 脱敏疑似密钥。</para>
/// <para>该实现持有文件句柄，需要释放；未释放时数据可能仍停留在缓冲区。</para>
/// </remarks>
public sealed class JsonlTraceSink : ITraceSink, IDisposable
{
    /// <summary>
    /// 当前轨迹文件格式版本。
    /// </summary>
    /// <remarks>
    /// 字段只增不改时无需升级版本；结构不兼容时才提升。
    /// </remarks>
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,

        // 轨迹文件供人工排查与 jq 分析，转义后的 \uXXXX 无法直接阅读。
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Lock _gate = new();
    private readonly StreamWriter _writer;
    private readonly TracingOptions _options;
    private long _sequence;
    private bool _disposed;

    /// <summary>
    /// 创建指向指定路径的轨迹输出。
    /// </summary>
    /// <param name="path">目标文件路径；父目录不存在时会自动创建。</param>
    /// <param name="options">可选的轨迹配置；为 <see langword="null"/> 时使用默认配置。</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> 为空时抛出。</exception>
    /// <exception cref="IOException">无法创建或打开目标文件时抛出。</exception>
    public JsonlTraceSink(string path, TracingOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _options = options ?? new TracingOptions();
        _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
        {
            // 内容增量逐行写入但不做自动刷新：AutoFlush 会把每次写入都变成一次写系统调用。
            AutoFlush = false,
        };
    }

    /// <summary>
    /// 记录一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    /// <remarks>
    /// 步骤记录频率低但重要性高，因此写入后立即刷新，保证即使进程异常终止也能看到完整步骤。
    /// </remarks>
    public void OnStep(AgentStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        var payload = NewPayload(
            $"step.{step.Phase.ToString().ToLowerInvariant()}",
            step.StartedAt ?? DateTimeOffset.UtcNow);

        payload["iteration"] = step.Iteration;
        payload["phase"] = step.Phase.ToString();

        AddText(payload, "agentName", step.AgentName);
        AddText(payload, "thought", step.Thought);
        AddText(payload, "toolName", step.ToolName);
        AddText(payload, "argumentsJson", step.ArgumentsJson);
        AddText(payload, "observation", step.Observation);
        AddText(payload, "finalAnswer", step.FinalAnswer);
        AddText(payload, "toolCallId", step.ToolCallId);
        AddText(payload, "errorName", step.ErrorName);
        AddText(payload, "errorReason", step.ErrorReason);
        AddText(payload, "terminationReason", step.TerminationReason);

        if (step.IsError)
        {
            payload["isError"] = true;
        }

        if (step.IsTruncated)
        {
            payload["isTruncated"] = true;
        }

        if (step.OutputLength is not null)
        {
            payload["outputLength"] = step.OutputLength.Value;
        }

        AddDuration(payload, "durationMs", step.Duration);
        AddDuration(payload, "timeToFirstTokenMs", step.TimeToFirstToken);
        AddUsage(payload, step.Usage);

        Write(payload, flush: true);
    }

    /// <summary>
    /// 记录一段内容增量。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    /// <remarks>
    /// 内容增量以独立的一行写入，字段名为 <c>delta</c>，
    /// 与步骤记录区分开以便区分两类事件。
    /// 默认不落盘：分片数量多，会显著放大文件体积。
    /// </remarks>
    public void OnContentDelta(string delta)
    {
        if (string.IsNullOrEmpty(delta) || !_options.IncludeContentDeltas)
        {
            return;
        }

        var payload = NewPayload("content.delta", DateTimeOffset.UtcNow);
        payload["delta"] = Prepare(delta);

        Write(payload, flush: false);
    }

    /// <summary>
    /// 记录一条轨迹事件。
    /// </summary>
    /// <param name="traceEvent">轨迹事件。</param>
    public void OnEvent(TraceEvent traceEvent)
    {
        ArgumentNullException.ThrowIfNull(traceEvent);

        var payload = NewPayload(EventTypeName(traceEvent.Type), traceEvent.Timestamp);

        if (traceEvent.Iteration is not null)
        {
            payload["iteration"] = traceEvent.Iteration.Value;
        }

        if (traceEvent.Attempt is not null)
        {
            payload["attempt"] = traceEvent.Attempt.Value;
        }

        AddText(payload, "agentName", traceEvent.AgentName);
        AddText(payload, "name", traceEvent.Name);
        AddText(payload, "toolCallId", traceEvent.ToolCallId);
        AddText(payload, "argumentsJson", traceEvent.ArgumentsJson);
        AddText(payload, "observation", traceEvent.Observation);
        AddText(payload, "thought", traceEvent.Thought);
        AddText(payload, "finalAnswer", traceEvent.FinalAnswer);
        AddText(payload, "delta", traceEvent.Delta);
        AddText(payload, "errorName", traceEvent.ErrorName);
        AddText(payload, "errorReason", traceEvent.ErrorReason);
        AddText(payload, "terminationReason", traceEvent.TerminationReason);
        AddText(payload, "summary", traceEvent.Summary);

        if (traceEvent.IsError)
        {
            payload["isError"] = true;
        }

        if (traceEvent.IsTruncated)
        {
            payload["isTruncated"] = true;
        }

        if (traceEvent.OutputLength is not null)
        {
            payload["outputLength"] = traceEvent.OutputLength.Value;
        }

        if (traceEvent.DurationMs is not null)
        {
            payload["durationMs"] = traceEvent.DurationMs.Value;
        }

        if (traceEvent.TimeToFirstTokenMs is not null)
        {
            payload["timeToFirstTokenMs"] = traceEvent.TimeToFirstTokenMs.Value;
        }

        AddUsage(payload, traceEvent.Usage);

        if (traceEvent.EstimatedCost is { } cost)
        {
            payload["estimatedCost"] = cost;
        }

        Write(payload, flush: true);
    }

    /// <summary>
    /// 释放文件句柄。
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _writer.Dispose();
        }
    }

    /// <summary>
    /// 构造带公共字段的载荷。
    /// </summary>
    private Dictionary<string, object?> NewPayload(string type, DateTimeOffset timestamp)
    {
        return new Dictionary<string, object?>
        {
            ["schemaVersion"] = CurrentSchemaVersion,
            ["seq"] = Interlocked.Increment(ref _sequence),
            ["timestamp"] = timestamp,
            ["type"] = type,
        };
    }

    /// <summary>
    /// 把事件类型映射为文件中的类型名。
    /// </summary>
    private static string EventTypeName(TraceEventType type) => type switch
    {
        TraceEventType.TurnStart => "turn.start",
        TraceEventType.TurnEnd => "turn.end",
        TraceEventType.ModelCall => "model.call",
        TraceEventType.ModelRetry => "model.retry",
        TraceEventType.ToolCall => "tool.call",
        TraceEventType.ToolResult => "tool.result",
        TraceEventType.ContentDelta => "content.delta",
        TraceEventType.Error => "error",
        TraceEventType.SessionSummary => "session.summary",
        _ => "unknown",
    };

    /// <summary>
    /// 写入一个文本字段；空值不写入。
    /// </summary>
    private void AddText(Dictionary<string, object?> payload, string key, string? value)
    {
        if (value is null)
        {
            return;
        }

        payload[key] = Prepare(value);
    }

    private static void AddDuration(Dictionary<string, object?> payload, string key, TimeSpan? value)
    {
        if (value is null)
        {
            return;
        }

        payload[key] = value.Value.TotalMilliseconds;
    }

    private static void AddUsage(Dictionary<string, object?> payload, TokenUsage? usage)
    {
        if (usage is null)
        {
            return;
        }

        payload["usage"] = new Dictionary<string, int>
        {
            ["promptTokens"] = usage.PromptTokens,
            ["completionTokens"] = usage.CompletionTokens,
            ["totalTokens"] = usage.TotalTokens,
            ["cacheReadTokens"] = usage.CacheReadTokens,
            ["cacheWriteTokens"] = usage.CacheWriteTokens,
            ["reasoningTokens"] = usage.ReasoningTokens,
        };
    }

    /// <summary>
    /// 脱敏并截断文本。
    /// </summary>
    /// <remarks>
    /// 截断长度以脱敏后的文本为准，但标注的原始长度取脱敏前的值，
    /// 便于判断内容被裁掉了多少。
    /// </remarks>
    private string Prepare(string text)
    {
        var originalLength = text.Length;
        var value = _options.RedactSecrets ? SecretRedactor.Redact(text) : text;

        if (value.Length <= _options.MaxEventChars)
        {
            return value;
        }

        var suffix = $"…[已截断，原始长度 {originalLength} 字符]";
        var keep = Math.Max(0, _options.MaxEventChars - suffix.Length);
        return string.Concat(value.AsSpan(0, keep), suffix);
    }

    /// <summary>
    /// 序列化并写入一行。
    /// </summary>
    /// <param name="payload">载荷。</param>
    /// <param name="flush">是否立即刷新到磁盘。</param>
    private void Write(Dictionary<string, object?> payload, bool flush)
    {
        var json = JsonSerializer.Serialize(payload, SerializerOptions);

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _writer.WriteLine(json);

            if (flush)
            {
                _writer.Flush();
            }
        }
    }
}
