namespace ReActAgent.Tests.Core;

using System.Text;
using Abstractions.Models;
using ReActAgent.Core.Sessions;

/// <summary>
/// 验证会话文件的增量读取。
/// </summary>
/// <remarks>
/// 列举会话时只读每个文件的头部即可拿到标识；
/// 这些用例把"不能整文件读取"钉成可执行的约束，而不是靠注释约定。
/// </remarks>
public sealed class SessionFileCodecTests
{
    [Fact]
    public void Serialize_中文内容_按原文写出而不是Unicode转义()
    {
        var codec = new SessionFileCodec();
        var session = new AgentSession
        {
            SessionId = "s-zh",
            Messages = [ChatMessage.User("你是「小艺」")]
        };

        var json = codec.Serialize(session);

        json.Should().Contain("你是「小艺」");
        json.Should().NotContain("\\u4F60");
        codec.Deserialize(json).Messages.Should().ContainSingle()
            .Which.Content.Should().Be("你是「小艺」");
    }

    [Fact]
    public void Serialize_带结构化交互的挂起会话_往返保留交互与工具参数()
    {
        var codec = new SessionFileCodec();
        var interaction = new PendingInteraction
        {
            Id = "interaction-1",
            Kind = PendingInteractionKind.Approval,
            Prompt = "允许写文件吗？",
            ToolName = "write_file",
            ArgumentsJson = """{"path":"report.txt"}""",
            Options =
            [
                new PendingInteractionOption { Value = "approve", Label = "允许" },
                new PendingInteractionOption { Value = "reject", Label = "拒绝" }
            ]
        };
        var session = new AgentSession
        {
            SessionId = "s1",
            State = AgentSessionState.Suspended,
            PendingToolCall = new ToolCall
            {
                Id = "call-1",
                FunctionName = "write_file",
                ArgumentsJson = """{"path":"report.txt"}"""
            },
            PendingInteraction = interaction
        };

        var restored = codec.Deserialize(codec.Serialize(session));

        restored.PendingInteraction.Should().BeEquivalentTo(interaction);
        restored.PendingToolCall.Should().BeEquivalentTo(session.PendingToolCall);
    }

    [Fact]
    public void TryReadSessionId_标识在文件头部_只读头部即可拿到()
    {
        var content = BuildDocument("head-session", 20000);

        using var stream = new HeadOnlyStream(Encoding.UTF8.GetBytes(content), 4096);

        var id = SessionFileCodec.TryReadSessionId(stream);

        id.Should().Be("head-session");
    }

    [Fact]
    public void TryReadSessionId_标识超出读取缓冲_返回null交给回落路径()
    {
        var content = BuildDocument("tail-session", 20000);

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        // 缓冲区刻意设得很小：头部读不到标识时应返回 null，而不是抛异常。
        var id = SessionFileCodec.TryReadSessionId(stream, 16);

        id.Should().BeNull();
    }

    [Fact]
    public void TryReadSessionId_内容不是合法JSON_返回null()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{ 不是合法 JSON"));

        SessionFileCodec.TryReadSessionId(stream).Should().BeNull();
    }

    [Fact]
    public void TryReadSessionId_空文件_返回null()
    {
        using var stream = new MemoryStream([]);

        SessionFileCodec.TryReadSessionId(stream).Should().BeNull();
    }

    [Fact]
    public void TryReadSessionId_文本版本_与流版本结果一致()
    {
        var content = BuildDocument("same-id", 3);

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        SessionFileCodec.TryReadSessionId(stream).Should()
            .Be(SessionFileCodec.TryReadSessionId(content));
    }

    /// <summary>
    /// 构造一份会话文件文本。
    /// </summary>
    /// <param name="sessionId">会话标识。</param>
    /// <param name="messageCount">消息条数；用来把文件正文撑大。</param>
    /// <returns>会话文件文本。</returns>
    private static string BuildDocument(string sessionId, int messageCount)
    {
        var messages = string.Join(
            ",",
            Enumerable.Range(0, messageCount).Select(i =>
                $"{{\"role\":\"User\",\"content\":\"消息内容-{i}-填充填充填充填充填充\",\"toolCalls\":null,\"toolCallId\":null}}"));

        return $"{{\"version\":1,\"sessionId\":\"{sessionId}\",\"createdAt\":\"2026-01-01T00:00:00+00:00\","
               + $"\"updatedAt\":\"2026-01-01T00:00:00+00:00\",\"messages\":[{messages}]}}";
    }

    /// <summary>
    /// 只允许读取前若干字节的流：超出即抛异常。
    /// </summary>
    /// <remarks>
    /// 用它证明读取确实停在了文件头部，而不是把整个文件读完。
    /// </remarks>
    private sealed class HeadOnlyStream : Stream
    {
        private readonly byte[] _content;
        private readonly int _limit;
        private int _position;

        public HeadOnlyStream(byte[] content, int limit)
        {
            _content = content;
            _limit = limit;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => _content.Length;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= _limit)
            {
                throw new IOException("不允许继续读取：读取必须停在文件头部。");
            }

            var allowed = Math.Min(count, _limit - _position);
            var copied = Math.Min(allowed, _content.Length - _position);

            Array.Copy(_content, _position, buffer, offset, copied);
            _position += copied;

            return copied;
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
