using System.Text.Encodings.Web;
using System.Text.Json;

namespace ReActAgent.Core.Reasoning.Textual;

/// <summary>
/// 从协议段落中提取工具调用请求。
/// </summary>
internal static class ActionParser
{
    /// <summary>
    /// 序列化纯文本参数时使用的选项。
    /// </summary>
    /// <remarks>
    /// 默认的 JSON 编码器会把非 ASCII 字符转义成 \uXXXX，
    /// 对模型而言这种参数既不可读也不必要，因此关闭该转义。
    /// </remarks>
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// 提取全部工具调用请求。
    /// </summary>
    /// <param name="segments">协议段落序列。</param>
    /// <returns>工具调用集合；模型未请求调用工具时返回空集合。</returns>
    /// <remarks>
    /// 单条回复中可能出现多个 <c>Action:</c>，此处按出现顺序全部提取，
    /// 以支持"一次回复请求多个工具"的场景。
    /// </remarks>
    public static IReadOnlyList<ParsedAction> Parse(IReadOnlyList<TextualSegment> segments)
    {
        var actions = new List<ParsedAction>();
        string? pendingName = null;
        string? pendingInput = null;

        foreach (var segment in segments)
        {
            switch (segment.Keyword)
            {
                case TextualKeyword.Action:
                    // 出现新的 Action 时先把上一个收尾：模型可能漏写 Action Input。
                    AddIfComplete(actions, pendingName, pendingInput);
                    pendingName = segment.Value.Trim();
                    pendingInput = null;
                    break;

                case TextualKeyword.ActionInput:
                    pendingInput = ThoughtParser.Join(segment);
                    break;

                default:
                    break;
            }
        }

        AddIfComplete(actions, pendingName, pendingInput);

        return actions;
    }

    private static void AddIfComplete(List<ParsedAction> actions, string? name, string? input)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        actions.Add(new ParsedAction(name.Trim(), NormalizeInput(input)));
    }

    /// <summary>
    /// 把 <c>Action Input</c> 的原始文本归一化为参数 JSON。
    /// </summary>
    /// <param name="raw">原始输入文本。</param>
    /// <returns>参数 JSON 文本。</returns>
    /// <remarks>
    /// 归一化规则：合法 JSON 对象原样保留；其他 JSON 字面量（数字、字符串、数组）
    /// 包装为 <c>{"input": ...}</c>；纯文本包装为 <c>{"input": "文本"}</c>。
    /// 这样既能兼容"参数为对象的常规写法"，也能兼容"参数为单值的老式写法"。
    /// </remarks>
    private static string NormalizeInput(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        text = StripCodeFence(text);

        if (text.Length == 0)
        {
            return "{}";
        }

        if (TryParseJson(text, out var element))
        {
            return element.ValueKind == JsonValueKind.Object
                ? text
                : $"{{\"input\":{text}}}";
        }

        return $"{{\"input\":{JsonSerializer.Serialize(text, SerializerOptions)}}}";
    }

    private static bool TryParseJson(string text, out JsonElement element)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            element = document.RootElement.Clone();
            return true;
        }
        catch (JsonException)
        {
            element = default;
            return false;
        }
    }

    /// <summary>
    /// 去掉包裹内容的 Markdown 代码块标记。
    /// </summary>
    /// <param name="text">原始文本。</param>
    /// <returns>去除代码块标记后的文本。</returns>
    /// <remarks>
    /// 部分模型习惯把 JSON 包在代码块里，必须容忍这种输出，
    /// 否则参数会被解析成一串带反引号的非法 JSON。
    /// </remarks>
    private static string StripCodeFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal))
        {
            return text;
        }

        var firstLineEnd = text.IndexOf('\n', StringComparison.Ordinal);
        if (firstLineEnd < 0)
        {
            return string.Empty;
        }

        var closing = text.LastIndexOf("```", StringComparison.Ordinal);
        if (closing <= firstLineEnd)
        {
            return string.Empty;
        }

        return text[(firstLineEnd + 1)..closing].Trim();
    }
}
