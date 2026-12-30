using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace ReActAgent.Mcp;

/// <summary>
/// 把 MCP 工具调用结果转换为可回喂模型的文本。
/// </summary>
internal static class McpContentExtractor
{
    /// <summary>
    /// 提取结果中的文本内容。
    /// </summary>
    /// <param name="result">工具调用结果。</param>
    /// <returns>可回喂模型的文本；没有任何内容时返回结果的 JSON 文本。</returns>
    public static string Extract(CallToolResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var parts = new List<string>();

        foreach (var block in result.Content)
        {
            Append(parts, block);
        }

        if (parts.Count > 0)
        {
            return string.Join(Environment.NewLine, parts);
        }

        // 没有文本内容但有结构化内容时，结构化数据本身就是工具产出。
        if (result.StructuredContent is { } structured)
        {
            return structured.GetRawText();
        }

        // 兜底：返回完整结果，避免把"空"误当成"工具没有返回任何东西"。
        return JsonSerializer.Serialize(result);
    }

    /// <summary>
    /// 把一个内容块转换为文本并追加到结果集合。
    /// </summary>
    private static void Append(List<string> parts, ContentBlock block)
    {
        switch (block)
        {
            case TextContentBlock text:
                parts.Add(text.Text);
                break;

            case ImageContentBlock image:
                parts.Add($"[图片内容:{image.MimeType}]");
                break;

            case AudioContentBlock audio:
                parts.Add($"[音频内容:{audio.MimeType}]");
                break;

            case EmbeddedResourceBlock embedded:
                parts.Add(DescribeResource(embedded.Resource));
                break;

            case ResourceLinkBlock link:
                parts.Add($"[资源链接:{link.Uri}]");
                break;

            // Sampling 相关的工具调用/结果块在协议 2026-07-28 已废弃，
            // SDK 禁止引用，统一落入默认分支。

            default:
                parts.Add($"[不支持的内容块:{block.Type}]");
                break;
        }
    }

    /// <summary>
    /// 描述嵌入的资源内容。
    /// </summary>
    private static string DescribeResource(ResourceContents resource)
    {
        return resource switch
        {
            TextResourceContents text => text.Text,
            BlobResourceContents blob => $"[嵌入资源:{blob.MimeType}]",
            _ => "[嵌入资源]"
        };
    }
}
