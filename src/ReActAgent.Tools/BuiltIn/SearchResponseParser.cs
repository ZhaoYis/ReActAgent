using System.Text.Json;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 表示一条搜索结果。
/// </summary>
/// <param name="Title">标题。</param>
/// <param name="Url">链接。</param>
/// <param name="Snippet">摘要。</param>
public sealed record SearchResult(string Title, string Url, string Snippet);

/// <summary>
/// 解析搜索接口返回的 JSON。
/// </summary>
/// <remarks>
/// <para><b>为什么容错：</b>搜索服务的返回结构差异很大：
/// 有的包在 <c>results</c> 里，有的在 <c>data</c> 里，有的直接是数组；
/// 字段名也有 <c>title</c>/<c>name</c>、<c>content</c>/<c>snippet</c> 之分。
/// 解析器只取"有标题或链接"的条目，取不到就跳过，不因个别字段缺失而整体失败。</para>
/// <para><b>失败语义：</b>不是合法 JSON 时返回空集合，由工具转成错误观测。</para>
/// <para><b>线程安全：</b>本类型不可变，静态方法无状态。</para>
/// </remarks>
public static class SearchResponseParser
{
    /// <summary>
    /// 解析搜索结果。
    /// </summary>
    /// <param name="json">响应 JSON 文本。</param>
    /// <param name="maxResults">最多返回多少条。</param>
    /// <returns>解析出的结果集合，按响应中的顺序排列。</returns>
    public static IReadOnlyList<SearchResult> Parse(string json, int maxResults)
    {
        if (string.IsNullOrWhiteSpace(json) || maxResults < 1)
        {
            return [];
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var candidates = ExtractArray(root);

        var results = new List<SearchResult>();

        foreach (var item in candidates)
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var title = ReadString(item, "title", "name", "heading");
            var url = ReadString(item, "url", "link", "href");
            var snippet = ReadString(item, "content", "snippet", "description", "text");

            // 标题与链接至少要有一个，否则对模型没有意义。
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(url))
            {
                continue;
            }

            results.Add(new SearchResult(title, url, snippet));

            if (results.Count >= maxResults)
            {
                break;
            }
        }

        return results;
    }

    /// <summary>
    /// 从响应中取出候选条目数组。
    /// </summary>
    /// <param name="root">响应根元素。</param>
    /// <returns>候选条目数组；找不到时返回空序列。</returns>
    private static IEnumerable<JsonElement> ExtractArray(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return root.EnumerateArray();
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        foreach (var name in new[] { "results", "data", "items", "webPages", "value" })
        {
            if (root.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array)
            {
                return array.EnumerateArray();
            }
        }

        return [];
    }

    /// <summary>
    /// 按候选字段名依次读取字符串值。
    /// </summary>
    /// <param name="element">条目元素。</param>
    /// <param name="names">候选字段名，按优先级排列。</param>
    /// <returns>第一个非空字符串；都没有时返回空字符串。</returns>
    private static string ReadString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!element.TryGetProperty(name, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString();

                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text.Trim();
                }
            }
        }

        return string.Empty;
    }
}
