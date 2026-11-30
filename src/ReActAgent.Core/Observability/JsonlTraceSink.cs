using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Observability;

/// <summary>
/// 把轨迹以 JSON Lines 格式追加写入文件的实现。
/// </summary>
/// <remarks>
/// <para>每行一个 JSON 对象，便于用 <c>grep</c>、<c>jq</c> 等工具做离线分析与回放。</para>
/// <para><b>写入策略：</b>内容增量频率很高（每个分片一行），若逐行落盘会产生大量写系统调用。
/// 因此内容增量走缓冲区，步骤记录与释放时显式刷新。
/// 代价是进程异常终止时最多丢失缓冲区里的少量内容——轨迹是诊断用途，可以接受。</para>
/// <para>该实现持有文件句柄，需要释放；未释放时数据可能仍停留在缓冲区。</para>
/// </remarks>
public sealed class JsonlTraceSink : ITraceSink, IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,

        // 轨迹文件供人工排查与 jq 分析，转义后的 \uXXXX 无法直接阅读。
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Lock _gate = new();
    private readonly StreamWriter _writer;
    private bool _disposed;

    /// <summary>
    /// 创建指向指定路径的轨迹输出。
    /// </summary>
    /// <param name="path">目标文件路径；父目录不存在时会自动创建。</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> 为空时抛出。</exception>
    /// <exception cref="IOException">无法创建或打开目标文件时抛出。</exception>
    public JsonlTraceSink(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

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

        var json = JsonSerializer.Serialize(step, SerializerOptions);

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _writer.WriteLine(json);
            _writer.Flush();
        }
    }

    /// <summary>
    /// 记录一段内容增量。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    /// <remarks>
    /// 内容增量以独立的一行写入，字段名为 <c>delta</c>，
    /// 与步骤记录区分开以便区分两类事件。
    /// </remarks>
    public void OnContentDelta(string delta)
    {
        if (string.IsNullOrEmpty(delta))
        {
            return;
        }

        var json = JsonSerializer.Serialize(new { delta }, SerializerOptions);

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _writer.WriteLine(json);
        }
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
}
