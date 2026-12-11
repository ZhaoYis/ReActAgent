using System.Runtime.CompilerServices;

namespace ReActAgent.OpenAI.Streaming;

/// <summary>
/// 解析 Server-Sent Events 文本流，产出事件携带的数据负载。
/// </summary>
internal static class SseStreamReader
{
    /// <summary>
    /// 从文本流中逐条读取 SSE 事件的数据负载。
    /// </summary>
    /// <param name="stream">待解析的响应流。</param>
    /// <param name="ct">取消令牌，用于中止正在进行的读取。</param>
    /// <returns>数据负载序列；不包含终止标记 <c>[DONE]</c>。</returns>
    public static async IAsyncEnumerable<string> ReadDataAsync(
        Stream stream,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);

        var payload = new System.Text.StringBuilder();

        while (true)
        {
            var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null)
            {
                break;
            }

            if (line.Length == 0)
            {
                // 空行代表事件结束，此处才产出累计的数据负载。
                if (payload.Length > 0)
                {
                    var data = payload.ToString();
                    payload.Clear();

                    if (data == "[DONE]")
                    {
                        yield break;
                    }

                    yield return data;
                }

                continue;
            }

            if (line.StartsWith(':'))
            {
                // 注释行：心跳与可读性提示，直接忽略。
                continue;
            }

            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var value = line["data:".Length..].TrimStart(' ');

            if (value.Length == 0)
            {
                continue;
            }

            if (payload.Length > 0)
            {
                payload.Append('\n');
            }

            payload.Append(value);
        }

        // 服务端可能在结束标记前直接断开连接，此时需要把残留负载产出。
        if (payload.Length > 0)
        {
            var data = payload.ToString();
            if (data != "[DONE]")
            {
                yield return data;
            }
        }
    }
}
