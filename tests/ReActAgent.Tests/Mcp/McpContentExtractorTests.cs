using System.Text.Json;
using ModelContextProtocol.Protocol;
using ReActAgent.Mcp;

namespace ReActAgent.Tests.Mcp;

/// <summary>
/// 验证 MCP 工具结果到文本观测的转换规则。
/// </summary>
public sealed class McpContentExtractorTests
{
    [Fact]
    public void Extract_文本块_按原样拼接()
    {
        var result = new CallToolResult
        {
            Content =
            [
                new TextContentBlock { Text = "第一段" },
                new TextContentBlock { Text = "第二段" }
            ]
        };

        var text = McpContentExtractor.Extract(result);

        text.Should().Contain("第一段");
        text.Should().Contain("第二段");
    }

    [Fact]
    public void Extract_图片与音频块_转换为占位说明()
    {
        var result = new CallToolResult
        {
            Content =
            [
                new ImageContentBlock { Data = new byte[] { 1, 2, 3 }, MimeType = "image/png" },
                new AudioContentBlock { Data = new byte[] { 4, 5, 6 }, MimeType = "audio/wav" }
            ]
        };

        var text = McpContentExtractor.Extract(result);

        text.Should().Contain("[图片内容:image/png]");
        text.Should().Contain("[音频内容:audio/wav]");
        text.Should().NotContain("AQID");
    }

    [Fact]
    public void Extract_文本型嵌入资源_返回资源正文()
    {
        var result = new CallToolResult
        {
            Content =
            [
                new EmbeddedResourceBlock
                {
                    Resource = new TextResourceContents
                        { Uri = "file:///a.txt", Text = "资源正文", MimeType = "text/plain" }
                }
            ]
        };

        McpContentExtractor.Extract(result).Should().Contain("资源正文");
    }

    [Fact]
    public void Extract_二进制嵌入资源_转换为占位说明()
    {
        var result = new CallToolResult
        {
            Content =
            [
                new EmbeddedResourceBlock
                {
                    Resource = new BlobResourceContents
                        { Uri = "file:///b.bin", Blob = new byte[] { 7, 8, 9 }, MimeType = "application/octet-stream" }
                }
            ]
        };

        var text = McpContentExtractor.Extract(result);

        text.Should().Contain("[嵌入资源:application/octet-stream]");
        text.Should().NotContain("BwgJ");
    }

    [Fact]
    public void Extract_资源链接_转换为占位说明()
    {
        var result = new CallToolResult
        {
            Content =
            [
                new ResourceLinkBlock { Uri = "https://example.com/a.txt", Name = "a" }
            ]
        };

        McpContentExtractor.Extract(result).Should().Contain("[资源链接:https://example.com/a.txt]");
    }

    [Fact]
    public void Extract_只有结构化内容_返回结构化JSON()
    {
        using var document = JsonDocument.Parse("""{"count":3}""");
        var result = new CallToolResult
        {
            Content = [],
            StructuredContent = document.RootElement.Clone()
        };

        McpContentExtractor.Extract(result).Should().Contain("\"count\":3");
    }

    [Fact]
    public void Extract_既无内容也无结构化数据_返回结果JSON兜底()
    {
        var result = new CallToolResult { Content = [] };

        var text = McpContentExtractor.Extract(result);

        text.Should().NotBeEmpty();
        text.Should().Contain("content");
    }
}
