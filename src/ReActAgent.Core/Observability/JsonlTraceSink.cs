using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把轨迹以 JSON Lines 格式追加写入文件的实现。
/// </summary>
public sealed class JsonlTraceSink : ITraceSinkContributor, IDisposable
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
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly Lock _gate = new();
    private readonly TracingOptions _options;
    private readonly string _path;
    private StreamWriter? _writer;
    private long _sequence;
    private bool _disposed;

    /// <summary>
    /// 使用轨迹配置初始化输出目标。
    /// </summary>
    /// <param name="options">
    /// 轨迹配置；提供目标文件路径与截断、脱敏开关。
    /// 路径为空时本实现不产生任何输出。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <remarks>
    /// 文件在首次写入时才打开：构造阶段不产生文件系统副作用，
    /// 未配置路径时也不会留下空文件。
    /// </remarks>
    public JsonlTraceSink(IOptions<TracingOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
        _path = _options.JsonlPath ?? string.Empty;
    }

    /// <summary>
    /// 获取该来源当前是否启用。
    /// </summary>
    /// <remarks>
    /// 未配置目标文件时不启用：没有目标文件的轨迹写入器没有意义。
    /// </remarks>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(_path);

    /// <summary>
    /// 记录一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    /// <remarks>
    /// 步骤写入后立即刷新，保证进程异常终止时也能看到完整步骤。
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

        Write(payload, true);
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

        Write(payload, false);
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

        Write(payload, true);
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
            _writer?.Dispose();
            _writer = null;
        }
    }

    /// <summary>
    /// 打开目标文件；尚未写入过内容时才真正创建。
    /// </summary>
    /// <returns>可写入的流写入器。</returns>
    /// <exception cref="IOException">无法创建或打开目标文件时抛出。</exception>
    private StreamWriter EnsureWriter()
    {
        if (_writer is not null)
        {
            return _writer;
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(_path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _writer = new StreamWriter(new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.Read))
        {
            // 内容增量逐行写入但不做自动刷新：AutoFlush 会把每次写入都变成一次写系统调用。
            AutoFlush = false
        };

        return _writer;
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
            ["type"] = type
        };
    }

    /// <summary>
    /// 把事件类型映射为文件中的类型名。
    /// </summary>
    private static string EventTypeName(TraceEventType type)
    {
        return type switch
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
            _ => "unknown"
        };
    }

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
            ["reasoningTokens"] = usage.ReasoningTokens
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
        // 未配置路径时不产出任何输出：没有目标文件的轨迹写入器没有意义。
        if (string.IsNullOrWhiteSpace(_path))
        {
            return;
        }

        var json = JsonSerializer.Serialize(payload, SerializerOptions);

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var writer = EnsureWriter();

            writer.WriteLine(json);

            if (flush)
            {
                writer.Flush();
            }
        }
    }
}
