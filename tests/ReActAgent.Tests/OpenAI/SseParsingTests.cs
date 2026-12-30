using System.Text;
using ReActAgent.OpenAI.Streaming;

namespace ReActAgent.Tests.OpenAI;

public sealed class SseParsingTests
{
    [Fact]
    public async Task ReadDataAsync_标准事件_逐条产出数据负载()
    {
        var stream = BuildStream("data: {\"a\":1}\n\ndata: {\"b\":2}\n\n");

        var payloads = await CollectAsync(stream);

        payloads.Should().Equal("{\"a\":1}", "{\"b\":2}");
    }

    [Fact]
    public async Task ReadDataAsync_包含DONE标记_在标记处结束()
    {
        var stream = BuildStream("data: {\"a\":1}\n\ndata: [DONE]\n\ndata: {\"b\":2}\n\n");

        var payloads = await CollectAsync(stream);

        payloads.Should().Equal("{\"a\":1}");
    }

    [Fact]
    public async Task ReadDataAsync_包含注释行_忽略注释()
    {
        var stream = BuildStream(": 这是心跳\n\ndata: {\"a\":1}\n\n");

        var payloads = await CollectAsync(stream);

        payloads.Should().Equal("{\"a\":1}");
    }

    [Fact]
    public async Task ReadDataAsync_多个data行组成一个事件_以换行拼接()
    {
        var stream = BuildStream("data: 第一行\ndata: 第二行\n\n");

        var payloads = await CollectAsync(stream);

        payloads.Should().Equal("第一行\n第二行");
    }

    [Fact]
    public async Task ReadDataAsync_事件跨chunk边界_仍能正确切分()
    {
        var raw = "data: {\"a\":1}\n\ndata: {\"b\":2}\n\n";
        var bytes = Encoding.UTF8.GetBytes(raw);

        // 用一个每次只吐出少量字节的流模拟分块到达
        var stream = new ChunkedStream(bytes, 3);

        var payloads = await CollectAsync(stream);

        payloads.Should().Equal("{\"a\":1}", "{\"b\":2}");
    }

    [Fact]
    public async Task ReadDataAsync_包含event与id字段_只取data字段()
    {
        var stream = BuildStream("event: message\nid: 42\ndata: {\"a\":1}\n\n");

        var payloads = await CollectAsync(stream);

        payloads.Should().Equal("{\"a\":1}");
    }

    private static Stream BuildStream(string content)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(content));
    }

    private static async Task<List<string>> CollectAsync(Stream stream)
    {
        var payloads = new List<string>();

        await foreach (var payload in SseStreamReader.ReadDataAsync(stream))
        {
            payloads.Add(payload);
        }

        return payloads;
    }

    /// <summary>
    /// 每次只吐出固定字节数的流，用于模拟分块到达。
    /// </summary>
    private sealed class ChunkedStream : Stream
    {
        private readonly byte[] _data;
        private readonly int _chunkSize;
        private int _position;

        public ChunkedStream(byte[] data, int chunkSize)
        {
            _data = data;
            _chunkSize = chunkSize;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => _data.Length;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = _data.Length - _position;
            if (remaining <= 0)
            {
                return 0;
            }

            var size = Math.Min(Math.Min(count, _chunkSize), remaining);
            Array.Copy(_data, _position, buffer, offset, size);
            _position += size;
            return size;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
